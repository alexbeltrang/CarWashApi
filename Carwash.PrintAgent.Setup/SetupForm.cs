using System.Diagnostics;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Carwash.PrintAgent;

namespace Carwash.PrintAgent.Setup;

internal sealed class SetupForm : Form
{
    private readonly string installDirectory;
    private readonly TextBox apiUrl = new() { Dock = DockStyle.Fill };
    private readonly ComboBox printer = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox token = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly TableLayoutPanel fields = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12), ColumnCount = 3 };

    public SetupForm(string installDirectory)
    {
        this.installDirectory = installDirectory;
        Text = "Configuración del agente de impresión CarWash";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(780, 560);
        Size = new Size(900, 690);
        MaximizeBox = false;

        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        Controls.Add(fields);

        AddMessage("Configure la API y la impresora de este equipo. Cree primero el agente en Swagger y pegue su token de un solo uso; no ingrese credenciales de administrador.");
        apiUrl.Text = ReadDefaultApiUrl();
        LoadSavedSettings();
        AddField("URL HTTPS de la API:", apiUrl);
        AddField("Impresora:", printer, CreateButton("Actualizar lista", (_, _) => RefreshPrinters()));
        RefreshPrinters();

        AddMessage("El token se oculta y se protege para esta cuenta de Windows. Al reconfigurar, deje el campo vacío para conservar la credencial actual.");
        AddField("Token único del agente:", token);
        AddCommandRow("Consultar impresoras:", "Get-Printer | Format-Table Name, DriverName, PortName, PrinterStatus -AutoSize");
        AddCommandRow("Probar conexión HTTPS:", ApiConnectionCommand(apiUrl.Text), apiHostBased: true);
        AddCommandRow("Consultar tarea:", "Get-ScheduledTask -TaskName 'CarWashPrintAgent' | Get-ScheduledTaskInfo");

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        var save = CreateButton("Guardar y activar", SaveAndStart);
        var cancel = CreateButton("Cancelar", (_, _) => Close());
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        AddWideRow(buttons);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private string ReadDefaultApiUrl()
    {
        var path = Path.Combine(installDirectory, "appsettings.json");
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.TryGetProperty("Agent", out var agent)
                && agent.TryGetProperty("ApiBaseUrl", out var value)
                && value.GetString() is { Length: > 0 } url)
                return url;
        }
        catch (IOException) { }
        catch (JsonException) { }
        return new PrintAgentOptions().ApiBaseUrl;
    }

    private void LoadSavedSettings()
    {
        var path = UserSettingsPath;
        if (!File.Exists(path)) return;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (!json.RootElement.TryGetProperty("Agent", out var agent)) return;
            if (agent.TryGetProperty("ApiBaseUrl", out var url) && url.GetString() is { Length: > 0 } savedUrl)
                apiUrl.Text = savedUrl;
            if (agent.TryGetProperty("PrinterName", out var name) && name.GetString() is { Length: > 0 } savedPrinter)
                printer.Text = savedPrinter;
        }
        catch (IOException ex)
        {
            MessageBox.Show($"No se pudo leer la configuración guardada: {ex.Message}", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (UnauthorizedAccessException ex)
        {
            MessageBox.Show($"No se pudo leer la configuración guardada: {ex.Message}", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (JsonException ex)
        {
            MessageBox.Show($"La configuración guardada no es válida: {ex.Message}", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RefreshPrinters()
    {
        var selected = printer.Text;
        printer.Items.Clear();
        foreach (string name in PrinterSettings.InstalledPrinters) printer.Items.Add(name);
        if (!string.IsNullOrWhiteSpace(selected)) printer.Text = selected;
        else if (printer.Items.Count > 0) printer.SelectedIndex = 0;
    }

    private void AddField(string label, Control control, Control? action = null)
    {
        var row = NewRow();
        fields.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        fields.Controls.Add(control, 1, row);
        if (action is not null) fields.Controls.Add(action, 2, row);
        else fields.SetColumnSpan(control, 2);
    }

    private void AddMessage(string text)
    {
        var row = NewRow();
        fields.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(820, 0),
            Padding = new Padding(0, 7, 0, 7)
        }, 0, row);
        fields.SetColumnSpan(fields.GetControlFromPosition(0, row)!, 3);
    }

    private void AddCommandRow(string label, string command, bool apiHostBased = false)
    {
        var row = NewRow();
        fields.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        var commandText = new TextBox { Text = command, ReadOnly = true, Dock = DockStyle.Fill };
        fields.Controls.Add(commandText, 1, row);
        if (apiHostBased) apiUrl.TextChanged += (_, _) => commandText.Text = ApiConnectionCommand(apiUrl.Text);
        fields.Controls.Add(CreateButton("Copiar", (_, _) =>
            CopyCommand(apiHostBased ? ApiConnectionCommand(apiUrl.Text) : commandText.Text)), 2, row);
    }

    private void AddWideRow(Control control)
    {
        var row = NewRow();
        fields.Controls.Add(control, 0, row);
        fields.SetColumnSpan(control, 3);
    }

    private int NewRow()
    {
        var row = fields.RowCount++;
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return row;
    }

    private static Button CreateButton(string text, EventHandler click)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(120, 32) };
        button.Click += click;
        return button;
    }

    private static void CopyCommand(string command)
    {
        try
        {
            Clipboard.SetText(command);
            MessageBox.Show("Comando copiado al portapapeles.", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (ExternalException ex)
        {
            MessageBox.Show($"No se pudo copiar el comando: {ex.Message}", "CarWash Print Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveAndStart(object? sender, EventArgs e)
    {
        var rawUrl = apiUrl.Text.Trim();
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            MessageBox.Show("Ingrese una URL HTTPS válida para la API.", "Configuración incompleta",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            apiUrl.Focus();
            return;
        }
        var printerName = printer.Text.Trim();
        if (printerName.Length == 0)
        {
            MessageBox.Show("Seleccione o escriba el nombre de la impresora.", "Configuración incompleta",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            printer.Focus();
            return;
        }
        var credentialExists = File.Exists(CredentialPath);
        if (string.IsNullOrWhiteSpace(token.Text) && !credentialExists)
        {
            MessageBox.Show("Pegue el token de agente creado desde Swagger.", "Configuración incompleta",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            token.Focus();
            return;
        }

        try
        {
            var settingsDirectory = Path.GetDirectoryName(UserSettingsPath)!;
            Directory.CreateDirectory(settingsDirectory);
            var normalizedUrl = rawUrl.EndsWith('/') ? rawUrl : rawUrl + "/";
            var settings = new
            {
                Agent = new
                {
                    ApiBaseUrl = normalizedUrl,
                    PrinterName = printerName,
                    PollIntervalSeconds = 1,
                    MaximumPaperWidthMm = 60
                }
            };
            File.WriteAllText(UserSettingsPath,
                JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            if (!string.IsNullOrWhiteSpace(token.Text)) new AgentCredentialStore().Save(token.Text.Trim());
            token.Clear();
            InstallAndStartTask();
            MessageBox.Show("El agente quedó configurado y se iniciará automáticamente al iniciar sesión con esta cuenta de Windows.",
                "Configuración completada", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"No se pudo configurar el agente: {ex.Message}", "Error de configuración",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void InstallAndStartTask()
    {
        var scriptPath = Path.Combine(installDirectory, "install-print-agent.ps1");
        if (!File.Exists(scriptPath)) throw new FileNotFoundException("No se encontró el instalador de inicio automático.", scriptPath);
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.StartInfo.ArgumentList.Add("-NoProfile");
        process.StartInfo.ArgumentList.Add("-ExecutionPolicy");
        process.StartInfo.ArgumentList.Add("Bypass");
        process.StartInfo.ArgumentList.Add("-File");
        process.StartInfo.ArgumentList.Add(scriptPath);
        process.StartInfo.ArgumentList.Add("-InstallDir");
        process.StartInfo.ArgumentList.Add(installDirectory);
        process.Start();
        var standardOutput = process.StandardOutput.ReadToEnd();
        var standardError = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(standardError)
                ? standardOutput : standardError.Trim());
    }

    private static string ApiConnectionCommand(string value)
    {
        var validUri = Uri.TryCreate(value, UriKind.Absolute, out var uri);
        var host = validUri ? uri!.Host : "api.example.com";
        var port = validUri ? uri!.Port : 443;
        return $"Test-NetConnection {host} -Port {port}";
    }

    private static string UserSettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CarWash", "PrintAgent", "appsettings.json");

    private static string CredentialPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CarWash", "PrintAgent", "credential.bin");
}
