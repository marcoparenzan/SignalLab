# Cosa, come, perché: un laboratorio di time series tutto .NET

*L'articolo dell'ultimo dell'anno, con il codice.*

Se nel 2027 dovessi dedicarmi a un solo progetto, sarebbe questo. Perché ci ho messo tanto a creare il framework ScienceSharp?

Se decidessimo di basarci sul Golden Circle di Simon Sinek "cosa, come, perché", ScienceSharp è il **come**. Il **cosa** è un'analisi formale
delle time series, cioè delle metriche derivate dalle letture IoT dei dispositivi. Il **perché** sono i KPI: il punto di
partenza, il motivo per cui si fa un'analisi, cioè dare risposte alle domande che l'azienda fa a noi, presunti esperti.

Il percorso è questo. Il cliente ci chiede perché un determinato processo non funziona. Che cosa facciamo? Un'analisi del
processo, acquisendo la telemetria da tutti gli attori coinvolti, siano essi persone o dispositivi elettromeccanici. Come?
Applicando algoritmi di data science alle serie di dati.

Partendo dalle librerie di ScienceSharp, costruire l'applicazione che segue, una demo con simulatore, è stata una questione
di ore. Si chiama **SignalLab**: una sola applicazione Blazor Server su .NET 11. Niente Python installato, niente broker da
configurare, niente database. L'interfaccia è in Tailwind CSS.

![La dashboard](images/dashboard.png)

## Il giro completo

1. Uno **script simulatore** genera i segnali e li pubblica in MQTT.
2. Un **broker MQTTnet** dentro l'applicazione li riceve e un ascoltatore li accoda in memoria.
3. Uno **script detector** calcola gli score con MàthemaSharp, applica l'isteresi e alza gli allarmi.
4. La **dashboard** mostra KPI, OEE, fermi e la coda delle notifiche; dal singolo allarme si scende sulla serie.
5. Un **assistente** laterale risponde a "che cosa sta succedendo?".

Gli script si scrivono nel browser, con Monaco, in PySharp, in C# o in MatSharp (la sintassi MATLAB). Ogni scenario è una
cartella, con il suo esplora file: puoi dividere il codice e lanciare lo script che vuoi, per simulare, per cercare gli
outlier o solo per un report.

![Editor e assistente](images/scripts-and-assistant.png)

## Il simulatore

Il modello fisico del fotovoltaico sta in un file a parte, `lib/pv_model.py`, che usano sia il simulatore sia il detector:

```python
GAIN = 0.04          # DC ampere per W/m2
EFFICIENCY = 0.97    # of the inverter


def dc_current(irradiance):
    return GAIN * irradiance


def ac_power(voltage, current, efficiency=EFFICIENCY):
    return efficiency * voltage * current / 1000
```

Il simulatore è un ciclo sul tempo: genera, ogni tanto rompe qualcosa, pubblica. Questo è un estratto di `simulator.py`:

```python
while sim.running:
    sun = max(0.0, math.sin(math.pi * (sim.hour - 6) / 14))
    if sim.uniform() < 0.01:                     # a cloud arrives...
        cloud = 0.45 + 0.5 * sim.uniform()
    cloud += (1.0 - cloud) * 0.04                # ...and leaves
    irradiance = 1000 * sun ** 1.3 * cloud

    current = dc_current(irradiance)
    # ...

    # --- injected anomalies ---
    if sim.at(11.5):
        sim.truth("pv/dc_current", "string lost", 2400)
    if sim.during(11.5, 2400):
        current *= 0.75
    # ...

    sim.publish("pv/irradiance", irradiance)
    sim.publish("pv/dc_current", current)
    sim.step()
```

`sim.truth` dichiara che cosa ho rotto e per quanto: il detector non lo vede, ma servirà per dargli il voto.

`sim` non è magia: è un oggetto C# che l'applicazione passa allo script, con i nomi in minuscolo perché Python e C# si
leggano allo stesso modo. Il tempo simulato avanza in `step`, che rallenta quanto basta per rispettare la velocità scelta:

```csharp
public void step()
{
    cancellation.ThrowIfCancellationRequested();
    time += dt;
    var current = Speed;
    if (current <= 0) return; // as fast as possible
    var wait = paceOrigin + (time - paceSimulated) / current - clock.Elapsed.TotalSeconds;
    if (wait > 0.005 && cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(Math.Min(wait, 1))))
        cancellation.ThrowIfCancellationRequested();
}
```

## Il trasporto: MQTT dentro l'applicazione

Ogni campione viaggia sul topic `signallab/{scenario}/{segnale}` con un payload `{"t": secondi, "v": valore}`. Il broker e
l'ascoltatore sono poche righe di MQTTnet:

```csharp
server = new MqttServerFactory().CreateMqttServer(options);
await server.StartAsync();

var factory = new MqttClientFactory();
listener = factory.CreateMqttClient();
listener.ApplicationMessageReceivedAsync += e => { Receive(e.ApplicationMessage); return Task.CompletedTask; };
await listener.ConnectAsync(ClientOptions("listener"), cancellationToken);
await listener.SubscribeAsync($"{Root}/#", cancellationToken: cancellationToken);
```

Quando lo script chiama `sim.publish`, il campione parte così:

```csharp
var payload = string.Create(CultureInfo.InvariantCulture, $"{{\"t\":{time:R},\"v\":{value:R},\"run\":{run}}}");
publisher!.PublishStringAsync($"{Root}/{scenario}/{signal}", payload, cancellationToken: cancellationToken).GetAwaiter().GetResult();
```

L'`InvariantCulture` non è un vezzo: con le impostazioni italiane la virgola decimale romperebbe il JSON. `run` numera
l'esecuzione, così i messaggi ancora in volo di quella precedente vengono scartati.

## La parte interessante: che cosa è un outlier

Un outlier non è un valore grande. È un valore che non ti aspetti, e quindi prima devi dire che cosa ti aspetti.

**Fotovoltaico.** Passa una nuvola e la corrente si dimezza: normalissimo. Se guardi la corrente grezza suoni l'allarme tutto
il giorno. Se guardi la differenza tra la corrente e quella che l'irraggiamento giustifica, la nuvola sparisce e restano il
connettore che fa arco e la stringa persa.

```python
residual = [current[i] - dc_current(irradiance[i]) for i in range(n)]
score = Outliers.RobustZScore(residual, 120, 30, 0.2, 6.0)
detect.score("pv/dc_current", score, 7.0, 3.5)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 1, 4):
    if e.PeakScore > 0:
        detect.alarm("pv/dc_current", e, "serious", "Current spike: check connectors")
    else:
        detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault")
```

**Linea di produzione.** Tre problemi, tre strumenti. Il picco di corrente di un inceppamento si vede con uno z-score robusto
(mediana e MAD, perché media e deviazione standard si fanno sporcare proprio da ciò che cerchi). Il cuscinetto che si consuma
non dà mai un singolo campione strano: serve un CUSUM, che accumula le piccole differenze. Il surriscaldamento ha già un limite
fisico, e lì basta l'isteresi.

```python
# 1. Sudden peaks: robust z-score. A stopped motor is not an outlier, so it is replaced by the nominal value.
load = [current[i] if running[i] > 0.5 else 12.0 for i in range(n)]
score = Outliers.RobustZScore(load, 120, 30, 0.2, 6.0)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 2, 3):
    detect.alarm("motor/current", e, "serious", "Current peak: possible jam")

# 2. Slow drift: CUSUM accumulates small deviations that no single sample shows.
level = [vibration[i] if running[i] > 0.5 else 2.0 for i in range(n)]
score = Outliers.Cusum(level, 2.0, 0.12, 1.5, 60.0)
for e in Outliers.Hysteresis(score, 25.0, 5.0, 3, 6):
    detect.alarm("motor/vibration", e, "warning", "Vibration drifting: check the bearing")

# 3. A physical limit, with hysteresis: alarm above 75 C, clear below 70 C.
excess = [max(0.0, t - 60.0) / 3.0 for t in temperature]
for e in Outliers.Hysteresis(excess, 5.0, 3.33, 3, 6):
    detect.alarm("motor/temperature", e, "critical", "Motor overheating")
```

**Assorbimento di un edificio.** 60 ampere sono normali a mezzogiorno e un problema alle tre di notte: si confronta con la
stessa ora dei giorni precedenti.

```python
current = detect.values("load/current")
score = Outliers.SeasonalScore(current, SAMPLES_PER_DAY, 3, 1.5)
for e in Outliers.Hysteresis(score, 6.0, 3.0, 2, 3):
    long_event = e.End - e.Start > 30
    detect.alarm("load/current", e, "warning" if long_event else "serious",
                 "Unusual consumption for this hour" if long_event else "Current peak")
```

![Score stagionale](images/seasonal.png)

## Tre linguaggi, gli stessi numeri

Lo stesso detector in C#:

```csharp
var score = OutlierScores.RobustZScore<double>(residual, 120, 30, 0.2, 6);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 1, 4))
    detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault");
```

E in MatSharp:

```matlab
score = outlier_robust(residual, 120, 30, 0.2, 6);
events = outlier_hysteresis(score, 7, 3.5, 1, 4);
for k = 1:size(events, 1)
  detect_alarm('pv/dc_current', events(k, :), 'critical', 'Current below the model: string fault');
end
```

Un test verifica che i tre simulatori producano gli stessi numeri.

## L'isteresi, ovvero come non farsi odiare dagli operatori

Con una sola soglia un segnale che balla intorno al limite genera decine di notifiche. Con due soglie (entro in allarme a 7,
esco a 3,5) e un numero minimo di campioni ne genera una, con un inizio, una fine e un picco.

In MàthemaSharp è un piccolo automa, `HysteresisTrigger<T>`, che riceve uno score alla volta e quindi funziona anche in
streaming:

```csharp
public OutlierEvent<T>? Push(T score)
{
    index++;
    var magnitude = T.Abs(score);
    if (!Active)
    {
        if (magnitude >= enter)
        {
            if (above == 0) { candidateStart = index; peak = index; peakScore = score; }
            else if (magnitude > T.Abs(peakScore)) { peak = index; peakScore = score; }
            if (++above >= minEnter) { Active = true; start = candidateStart; end = index; below = 0; }
        }
        else above = 0;
        return null;
    }
    if (magnitude > T.Abs(peakScore)) { peak = index; peakScore = score; }
    if (magnitude >= exit) { end = index; below = 0; return null; }
    if (++below < minExit) return null;
    Active = false; above = 0;
    return new OutlierEvent<T>(start, end, peak, peakScore, false);
}
```

Il risultato è espresso in indici dei campioni; è `detect.alarm` a tradurlo in istanti e valori per la coda delle notifiche:

```csharp
var t = times(signal);
Detections.Add(new Detection(signal, severity.ToLowerInvariant(), message,
    t[e.Start], t[e.End], t[e.Peak], values(signal)[e.Peak], e.PeakScore, e.Active));
```

![Drill down](images/drill-down.png)

Il grafico multi-asse è diventato un componente Blazor di PlotSharp, riutilizzabile in altre applicazioni. Nella pagina è una
riga:

```razor
<TimeSeriesChart @ref="chart" Series="BuildSeries()" Stacked="stacked" Score="BuildScore()" Axis="TimeAxis.Clock" />
```

Un dettaglio che ho imparato facendolo: se l'anomalia dura a lungo, finisce nella finestra di riferimento e diventa "la nuova
normalità". Per questo i campioni chiaramente anomali non entrano nel riferimento, a meno che il cambiamento non duri tanto da
essere davvero un nuovo livello.

## Il perché: i KPI

Uno scenario dichiara in `scenario.json` i numeri che interessano a chi fa le domande:

```json
"kpis": [
  { "label": "Pieces made", "signal": "line/pieces", "aggregate": "last", "unit": "pcs" },
  { "label": "Scrap", "signal": "line/scrap", "aggregate": "last", "unit": "pcs" }
]
```

Per la linea di produzione c'è anche l'OEE, il prodotto di disponibilità, prestazione e qualità:

```csharp
public sealed record Oee(double Availability, double Performance, double Quality, double Stops, double DowntimeSeconds)
{
    public double Value => Availability * Performance * Quality;
}
```

## Ho misurato se funziona, con un limite

Il simulatore dichiara quali anomalie ha iniettato; il detector non le vede. Così la dashboard può dire recall e precision.
Sui tre scenari il recall è del 100% e la precision del 100% in due e dell'80% nel terzo.

Il voto si dà per eventi, non per campioni: un allarme è giusto se si sovrappone a un'anomalia vera, con un po' di tolleranza.

```csharp
bool Overlaps((double Start, double End) d, (double Start, double End) t) => d.Start <= t.End + tolerance && d.End >= t.Start - tolerance;
var correct = detected.Count(d => truth.Any(t => Overlaps(d, t)));
var found = truth.Count(t => detected.Any(d => Overlaps(d, t)));
```

Attenzione a che cosa significa: sono **dati simulati da me, con soglie scelte da me**. Dimostra che la catena funziona e che
le tecniche sono quelle giuste, non che su un impianto vero andrà così.

L'80% è istruttivo: un picco del secondo giorno produce il terzo giorno, alla stessa ora, un allarme fantasma, perché con due
soli giorni precedenti la mediana è la loro media. L'ho lasciato lì.

## Che cosa mancava

MàthemaSharp aveva già ARIMA, Kalman, STL, Holt-Winters, GARCH. Non aveva il pezzo più operativo: score di outlier causali,
CUSUM, isteresi e valutazione degli eventi. L'ho aggiunto alla libreria, non all'applicazione, e con lo stesso stile: generico
su `IFloatingPointIeee754<T>`.

## L'assistente

A ogni domanda riceve KPI, allarmi, statistiche e lo script del detector, e risponde su quelli. Non decide nulla e non tocca
nulla: gli allarmi li alza il codice, che si può leggere e testare.

Il modello sta su Azure AI Foundry, e le istruzioni che riceve insieme ai dati sono queste:

```csharp
text.AppendLine("Answer in the language of the question, briefly, using only the data below. Say so when the data are not enough.");
```

La chiamata è un `HttpClient`, senza SDK:

```csharp
var messages = new List<object> { new { role = "system", content = Context() } };
messages.AddRange(history.TakeLast(12).Select(m => (object)new { role = m.Role, content = m.Content }));
using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = JsonContent.Create(new { model, messages }) };
request.Headers.Add("api-key", apiKey);
```

Le chiavi stanno fuori dai sorgenti, e senza configurazione tutto il resto funziona lo stesso.

## Come si fa a provarlo

Il codice è su GitHub: [github.com/marcoparenzan/SignalLab](https://github.com/marcoparenzan/SignalLab).

```sh
dotnet run --project src/SignalLab -c Release
```

Poi <http://localhost:5280>, scenario, Play.

Oppure provala online: [signallab-marcoparenzan.azurewebsites.net](https://signallab-marcoparenzan.azurewebsites.net). È una demo
senza assistente, più lenta che in locale, e la simulazione è una sola, condivisa fra tutti i visitatori. Una nota se la
installi per conto tuo: l'applicazione esegue il codice scritto nell'editor e non ha un login.

## Chi ve lo sta dicendo?

Un programmatore .NET che fino a oggi era sostanzialmente incapace di mettere a terra un intero processo end-to-end. Adesso,
con ScienceSharp, è possibile.

Ovviamente mancano altri pezzi, sia ben chiaro. Ma ci sto già lavorando: gli scenari, l'infrastruttura IoT, il gateway e
altre cosette che sto preparando. Il vero valore che il cliente riconosce, però, sono le risposte alle sue domande.

Buon 2027 a tutti!

#dotnet #blazor #mqtt #timeseries #datascience #iiot #kpi
