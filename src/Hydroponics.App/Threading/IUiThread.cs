namespace Hydroponics.App.Threading;

public interface IUiThread
{
    void Post(Action action);
}

public sealed class InlineUiThread : IUiThread
{
    public void Post(Action action) => action();
}
