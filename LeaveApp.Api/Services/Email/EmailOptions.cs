namespace LeaveApp.Api.Services.Email;

public class EmailOptions
{
    public string Mode { get; set; } = "File"; // "Smtp" or "File"
    public string From { get; set; } = "no-reply@localhost";

    public SmtpOptions Smtp { get; set; } = new();
    public FileOptions File { get; set; } = new();

    public class SmtpOptions
    {
        public string Host { get; set; } = "localhost";
        public int Port { get; set; } = 25;
        public string? User { get; set; }
        public string? Password { get; set; }
        public bool EnableSsl { get; set; } = false;
    }

    public class FileOptions
    {
        public string Directory { get; set; } = "EmailsOut";
    }
}
