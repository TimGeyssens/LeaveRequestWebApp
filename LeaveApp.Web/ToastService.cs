using System.Collections.Concurrent;

namespace LeaveApp.Web;

public enum ToastLevel { Info, Success, Error }

public record ToastMessage(string Message, ToastLevel Level, TimeSpan? Duration = null);

public class ToastService
{
    private readonly ConcurrentBag<Action<ToastMessage>> _subscribers = new();

    public IDisposable Subscribe(Action<ToastMessage> handler)
    {
        _subscribers.Add(handler);
        return new Unsubscriber(_subscribers, handler);
    }

    public void ShowInfo(string message, TimeSpan? duration = null) => Publish(new ToastMessage(message, ToastLevel.Info, duration));
    public void ShowSuccess(string message, TimeSpan? duration = null) => Publish(new ToastMessage(message, ToastLevel.Success, duration));
    public void ShowError(string message, TimeSpan? duration = null) => Publish(new ToastMessage(message, ToastLevel.Error, duration));

    private void Publish(ToastMessage toast)
    {
        foreach (var s in _subscribers.ToArray())
        {
            try { s(toast); } catch { /* ignore */ }
        }
    }

    private sealed class Unsubscriber : IDisposable
    {
        private readonly ConcurrentBag<Action<ToastMessage>> _bag;
        private readonly Action<ToastMessage> _handler;
        public Unsubscriber(ConcurrentBag<Action<ToastMessage>> bag, Action<ToastMessage> handler)
        {
            _bag = bag; _handler = handler;
        }
        public void Dispose()
        {
            var list = _bag.ToList();
            if (list.Remove(_handler))
            {
                while (_bag.TryTake(out _)) { }
                foreach (var h in list) _bag.Add(h);
            }
        }
    }
}
