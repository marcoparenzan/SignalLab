# Simulare, ascoltare, accorgersi: un laboratorio di time series tutto .NET

*L'articolo dell'ultimo dell'anno, con il codice.*

Qualche giorno fa raccontavo di PySharp, un interprete Python scritto in .NET, e dell'ecosistema che ne è nato. Restava una
domanda: tutta quella roba, messa insieme, serve a fare qualcosa? Ho scelto un problema che conosco dal mondo industriale: un
impianto produce segnali, e io voglio sapere quando succede qualcosa che non dovrebbe.

Il risultato si chiama **SignalLab**: una sola applicazione Blazor Server su .NET 11. Niente Python installato, niente broker
da configurare, niente database. L'interfaccia è in Tailwind CSS.

![La dashboard](images/dashboard.png)

## Il giro completo

1. Uno **script simulatore** genera i segnali e li pubblica in MQTT.
2. Un **broker MQTTnet** dentro l'applicazione li riceve e un ascoltatore li accoda in memoria.
3. Uno **script detector** calcola gli score con MàthemaSharp, applica l'isteresi e alza gli allarmi.
4. La **dashboard** mostra KPI, OEE, fermi e la coda delle notifiche; dal singolo allarme si scende sulla serie.
5. Un **assistente** laterale risponde a "che cosa sta succedendo?".

Gli script si scrivono nel browser, con Monaco, in PySharp, in C# o in MatSharp (la sintassi MATLAB). Ogni scenario è una cartella, con il suo esplora file:
puoi dividere il codice (il modello fisico del fotovoltaico sta in un file che usano sia il simulatore sia il detector) e
lanciare lo script che vuoi, per simulare, per cercare gli outlier o solo per un report.

![Editor e assistente](images/scripts-and-assistant.png)

PySharp e C# sono la stessa cosa, e MatSharp cambia solo la forma:

```python
score = Outliers.RobustZScore(residual, 120, 30, 0.2, 6.0)
for e in Outliers.Hysteresis(score, 7.0, 3.5, 1, 4):
    detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault")
```

```csharp
var score = OutlierScores.RobustZScore<double>(residual, 120, 30, 0.2, 6);
foreach (var e in OutlierEvents.Hysteresis<double>(score, 7, 3.5, 1, 4))
    detect.alarm("pv/dc_current", e, "critical", "Current below the model: string fault");
```

```matlab
score = outlier_robust(residual, 120, 30, 0.2, 6);
events = outlier_hysteresis(score, 7, 3.5, 1, 4);
for k = 1:size(events, 1)
  detect_alarm('pv/dc_current', events(k, :), 'critical', 'Current below the model: string fault');
end
```

Un test verifica che i tre simulatori producano gli stessi numeri. Il grafico multi-asse è diventato un componente Blazor di
PlotSharp, `TimeSeriesChart`, riutilizzabile in altre applicazioni.

## La parte interessante: che cosa è un outlier

Un outlier non è un valore grande. È un valore che non ti aspetti, e quindi prima devi dire che cosa ti aspetti.

**Fotovoltaico.** Passa una nuvola e la corrente si dimezza: normalissimo. Se guardi la corrente grezza suoni l'allarme tutto
il giorno. Se guardi la differenza tra la corrente e quella che l'irraggiamento giustifica, la nuvola sparisce e restano il
connettore che fa arco e la stringa persa.

**Linea di produzione.** Tre problemi, tre strumenti. Il picco di corrente di un inceppamento si vede con uno z-score robusto
(mediana e MAD, perché media e deviazione standard si fanno sporcare proprio da ciò che cerchi). Il cuscinetto che si consuma
non dà mai un singolo campione strano: serve un CUSUM, che accumula le piccole differenze. Il surriscaldamento ha già un limite
fisico, e lì basta l'isteresi.

**Assorbimento di un edificio.** 60 ampere sono normali a mezzogiorno e un problema alle tre di notte: si confronta con la
stessa ora dei giorni precedenti.

![Score stagionale](images/seasonal.png)

## L'isteresi, ovvero come non farsi odiare dagli operatori

Con una sola soglia un segnale che balla intorno al limite genera decine di notifiche. Con due soglie (entro in allarme a 7,
esco a 3,5) e un numero minimo di campioni ne genera una, con un inizio, una fine e un picco.

![Drill down](images/drill-down.png)

Un dettaglio che ho imparato facendolo: se l'anomalia dura a lungo, finisce nella finestra di riferimento e diventa "la nuova
normalità". Per questo i campioni chiaramente anomali non entrano nel riferimento, a meno che il cambiamento non duri tanto da
essere davvero un nuovo livello.

## Ho misurato se funziona, con un limite

Il simulatore dichiara quali anomalie ha iniettato; il detector non le vede. Così la dashboard può dire recall e precision.
Sui tre scenari il recall è del 100% e la precision del 100% in due e dell'80% nel terzo.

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

## Come si fa a provarlo

Il codice è su GitHub: [github.com/marcoparenzan/SignalLab](https://github.com/marcoparenzan/SignalLab).

```sh
dotnet run --project src/SignalLab -c Release
```

Poi <http://localhost:5280>, scenario, Play. Una nota: l'applicazione esegue il codice che scrivi nell'editor, quindi gira in
locale e lì deve restare.

Come il resto di ScienceSharp, l'ho costruito con Claude: io ho messo gli obiettivi e gli scenari.

Buon anno.
