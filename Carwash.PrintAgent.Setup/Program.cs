namespace Carwash.PrintAgent.Setup;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var installDirectory = args.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(installDirectory) || !File.Exists(Path.Combine(installDirectory, "Carwash.PrintAgent.exe")))
        {
            MessageBox.Show("No se encontró el agente instalado.", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Application.Run(new SetupForm(installDirectory));
    }
}
