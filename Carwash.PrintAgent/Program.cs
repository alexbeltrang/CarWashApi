using Carwash.PrintAgent;
using Carwash.Printing.Windows;

if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("PRINT_AGENT_WINDOWS_REQUIRED");

if (args.Length == 1 && args[0] == "--configure-token")
{
    Console.Write("Agente token: ");
    var secret = ReadHidden();
    new AgentCredentialStore().Save(secret);
    Console.WriteLine("Credencial protegida para la cuenta actual de Windows.");
    return;
}

var builder = Host.CreateApplicationBuilder(args);
var userSettings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "CarWash", "PrintAgent", "appsettings.json");
builder.Configuration.AddJsonFile(userSettings, optional: true, reloadOnChange: false);
var agentOptions = builder.Configuration.GetSection("Agent").Get<PrintAgentOptions>() ?? new PrintAgentOptions();
builder.Services.Configure<PrintAgentOptions>(builder.Configuration.GetSection("Agent"));
builder.Services.AddWindowsService(options => options.ServiceName = "CarWash Print Agent");
builder.Services.AddHttpClient("PrintAgent", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IAgentCredentialStore, AgentCredentialStore>();
builder.Services.AddSingleton<IReceiptPrinter>(new WindowsReceiptPrinter(agentOptions.MaximumPaperWidthMm));
builder.Services.AddHostedService<PrintAgentWorker>();

var host = builder.Build();
host.Run();

static string ReadHidden()
{
    var characters = new List<char>();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace)
        {
            if (characters.Count > 0) characters.RemoveAt(characters.Count - 1);
            continue;
        }
        if (!char.IsControl(key.KeyChar)) characters.Add(key.KeyChar);
    }
    Console.WriteLine();
    return new string(characters.ToArray());
}
