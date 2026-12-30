namespace DeckBuilder.Infrastructure;

internal static class ScryfallRequestThrottle
{
    private static readonly SemaphoreSlim RequestGate = new(1, 1);
    private static readonly TimeSpan RequestDelay = TimeSpan.FromMilliseconds(750);

    public static async Task<HttpResponseMessage> SendAsync(
        Func<Task<HttpResponseMessage>> sendRequest,
        CancellationToken cancellationToken)
    {
        await RequestGate.WaitAsync(cancellationToken);
        try
        {
            await Task.Delay(RequestDelay, cancellationToken);
            return await sendRequest();
        }
        finally
        {
            RequestGate.Release();
        }
    }
}
