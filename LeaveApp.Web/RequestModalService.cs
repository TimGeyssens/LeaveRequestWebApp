namespace LeaveApp.Web
{
    public class RequestModalService
    {
        public event Action? OpenRequested;

        public void OpenNewRequest() => OpenRequested?.Invoke();
    }
}
