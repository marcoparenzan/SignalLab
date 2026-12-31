using Microsoft.AspNetCore.Components;

namespace SignalLab.Components;

/// <summary>A component that redraws itself periodically while it is shown: the simulation runs outside the UI.</summary>
public abstract class Refreshing : ComponentBase, IDisposable
{
    private PeriodicTimer? timer;

    protected virtual TimeSpan Interval => TimeSpan.FromMilliseconds(700);

    protected override void OnAfterRender(bool firstRender)
    {
        if (!firstRender) return;
        timer = new PeriodicTimer(Interval);
        _ = LoopAsync(timer);
    }

    private async Task LoopAsync(PeriodicTimer source)
    {
        try
        {
            while (await source.WaitForNextTickAsync())
                await InvokeAsync(async () => { await TickAsync(); StateHasChanged(); });
        }
        catch (Exception e) when (e is ObjectDisposedException or OperationCanceledException or Microsoft.JSInterop.JSDisconnectedException) { }
    }

    protected virtual Task TickAsync() => Task.CompletedTask;

    public virtual void Dispose()
    {
        timer?.Dispose();
        GC.SuppressFinalize(this);
    }
}
