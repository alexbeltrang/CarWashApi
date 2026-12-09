using Carwash.API.Context;
using Carwash.API.Configuration;
using Carwash.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using System.Data;

var builder = WebApplication.CreateBuilder(args);
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Configuration.AddJsonFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "SplashCar", "printing.json"), optional: true, reloadOnChange: false);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

builder.Services.AddControllers();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<Carwash.API.Configuration.SessionOptions>()
    .Bind(builder.Configuration.GetSection(Carwash.API.Configuration.SessionOptions.SectionName))
    .Validate(options => options.IdleTimeoutMinutes is > 0 and <= 1440
        && options.AbsoluteLifetimeHours is > 0 and <= 168 && options.MaxSessions is > 0 and <= 10000)
    .ValidateOnStart();
builder.Services.AddSingleton<ApiSessionStore>();
builder.Services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, _ => { })
    .AddScheme<AuthenticationSchemeOptions, PrintAgentAuthenticationHandler>(PrintAgentAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddScoped<IAuthorizationHandler, AdministradorAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AdministradorAuthorizationHandler.PolicyName, policy =>
        policy.AddAuthenticationSchemes(SessionAuthenticationHandler.SchemeName).RequireAuthenticatedUser()
            .AddRequirements(new AdministradorRequirement()));
    options.AddPolicy(PrintAgentAuthenticationHandler.PolicyName, policy =>
        policy.AddAuthenticationSchemes(PrintAgentAuthenticationHandler.SchemeName).RequireAuthenticatedUser());
});
builder.Services.AddOptions<WhatsAppOptions>()
    .Bind(builder.Configuration.GetSection(WhatsAppOptions.SectionName));
builder.Services.AddOptions<EmailOptions>()
    .Bind(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.AddHttpClient<IWhatsAppClient, MetaWhatsAppClient>(client =>
{
    client.BaseAddress = new Uri("https://graph.facebook.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddScoped<WhatsAppTemplateBuilder>();
builder.Services.AddScoped<WhatsAppNotificationService>();
builder.Services.AddScoped<EmailNotificationService>();
builder.Services.AddScoped<RetiroVehiculosService>();
builder.Services.AddScoped<EmpresaService>();
builder.Services.AddScoped<FacturacionService>();
builder.Services.AddScoped<IFacturacionService>(services => services.GetRequiredService<FacturacionService>());
builder.Services.AddOptions<PrintingOptions>().Bind(builder.Configuration.GetSection("Printing"))
    .Validate(options => options.PaperWidthMm is 58 or 60 or 80)
    .ValidateOnStart();
if (OperatingSystem.IsWindows()) builder.Services.AddSingleton<IReceiptPrinter, WindowsReceiptPrinter>();
else builder.Services.AddSingleton<IReceiptPrinter, UnavailableReceiptPrinter>();
builder.Services.AddScoped<ImpresionComprobantesService>();
builder.Services.AddScoped<IImpresionComprobantesService>(services => services.GetRequiredService<ImpresionComprobantesService>());
builder.Services.AddScoped<PrintAgentSchemaInitializer>();
builder.Services.AddScoped<PrintAgentCredentialService>();
builder.Services.AddScoped<PrintAgentQueueService>();
builder.Services.AddScoped<IEmailClient, SmtpEmailClient>();
builder.Services.AddScoped<ReporteVentasService>();
builder.Services.AddScoped<IFormaPagoAdministracionService, FormaPagoAdministracionService>();
builder.Services.AddScoped<ITipoVehiculoAdministracionService, TipoVehiculoAdministracionService>();
builder.Services.AddScoped<CajaSchemaInitializer>();
builder.Services.AddScoped<OperarioComisionesSchemaInitializer>();
builder.Services.AddScoped<CajaDiariaService>();

// SQLite
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        Description = "Token devuelto por POST /api/Auth/login para rutas de usuario/admin, o credencial del agente para rutas /api/print-agent."
    });
    options.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
    options.OperationFilter<SwaggerAllowAnonymousOperationFilter>();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await scope.ServiceProvider.GetRequiredService<OperarioComisionesSchemaInitializer>().InitializeAsync();
    db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS WhatsAppNotifications (
            Id INTEGER NOT NULL CONSTRAINT PK_WhatsAppNotifications PRIMARY KEY AUTOINCREMENT,
            IdTurno INTEGER NOT NULL,
            DestinatarioNormalizado TEXT NOT NULL,
            Estado TEXT NOT NULL,
            Intentos INTEGER NOT NULL,
            MessageIdExterno TEXT NULL,
            FbTraceId TEXT NULL,
            UltimoErrorCodigo TEXT NULL,
            CreadoEn TEXT NOT NULL,
            ActualizadoEn TEXT NOT NULL,
            ProximoIntentoEn TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_WhatsAppNotifications_IdTurno
            ON WhatsAppNotifications (IdTurno);
        CREATE TABLE IF NOT EXISTS EmailNotifications (
            Id INTEGER NOT NULL CONSTRAINT PK_EmailNotifications PRIMARY KEY AUTOINCREMENT,
            IdTurno INTEGER NOT NULL,
            Destinatario TEXT NOT NULL,
            Estado TEXT NOT NULL,
            Intentos INTEGER NOT NULL,
            UltimoErrorCodigo TEXT NULL,
            CreadoEn TEXT NOT NULL,
            ActualizadoEn TEXT NOT NULL,
            ProximoIntentoEn TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_EmailNotifications_IdTurno
            ON EmailNotifications (IdTurno);
        CREATE TABLE IF NOT EXISTS ComprobantesRetiro (
            IdTurno INTEGER NOT NULL CONSTRAINT PK_ComprobantesRetiro PRIMARY KEY,
            Codigo TEXT NOT NULL,
            CreadoEn TEXT NOT NULL,
            EntregadoEn TEXT NULL,
            EntregadoPor INTEGER NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_ComprobantesRetiro_Codigo
            ON ComprobantesRetiro (Codigo);
        CREATE TABLE IF NOT EXISTS ImpresionesComprobante (
            SolicitudId TEXT NOT NULL CONSTRAINT PK_ImpresionesComprobante PRIMARY KEY,
            IdTurno INTEGER NOT NULL,
            AnchoMm INTEGER NOT NULL,
            SolicitadoPor INTEGER NOT NULL,
            Impresora TEXT NOT NULL,
            Estado TEXT NOT NULL,
            Texto TEXT NOT NULL,
            CreadoEn TEXT NOT NULL,
            ActualizadoEn TEXT NOT NULL,
            ErrorCodigo TEXT NULL,
            AgenteId TEXT NULL,
            SesionAgenteId TEXT NULL,
            ClaimRequestId TEXT NULL,
            ClaimedAt TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_ImpresionesComprobante_IdTurno_CreadoEn
            ON ImpresionesComprobante (IdTurno, CreadoEn);
        CREATE TABLE IF NOT EXISTS AgentesImpresion (
            Id TEXT NOT NULL CONSTRAINT PK_AgentesImpresion PRIMARY KEY,
            Nombre TEXT NOT NULL,
            TokenHash TEXT NOT NULL,
            CreadoEn TEXT NOT NULL,
            RevocadoEn TEXT NULL,
            UltimaConexionEn TEXT NULL,
            SesionActualId TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_AgentesImpresion_TokenHash ON AgentesImpresion (TokenHash);
        CREATE TABLE IF NOT EXISTS ServicioCancelaciones (
            Id INTEGER NOT NULL CONSTRAINT PK_ServicioCancelaciones PRIMARY KEY AUTOINCREMENT,
            IdTurnoServicio INTEGER NOT NULL,
            IdTurno INTEGER NOT NULL,
            IdServicio INTEGER NOT NULL,
            NombreServicio TEXT NOT NULL,
            NumeroTurno TEXT NULL,
            FechaHoraCancelacionUtc TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_ServicioCancelaciones_FechaHoraCancelacionUtc_Id
            ON ServicioCancelaciones (FechaHoraCancelacionUtc, Id);
        CREATE TABLE IF NOT EXISTS Empresa (
            Id INTEGER NOT NULL CONSTRAINT PK_Empresa PRIMARY KEY CHECK (Id = 1),
            DatosJson TEXT NOT NULL,
            Revision INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS ConfiguracionFacturacion (
            Id INTEGER NOT NULL CONSTRAINT PK_ConfiguracionFacturacion PRIMARY KEY CHECK (Id = 1),
            DatosJson TEXT NOT NULL,
            Revision INTEGER NOT NULL,
            SiguienteNumero INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS ConfiguracionNomina (
            Id INTEGER NOT NULL CONSTRAINT PK_ConfiguracionNomina PRIMARY KEY CHECK (Id = 1),
            AplicarAjusteInasistencia INTEGER NOT NULL DEFAULT 1,
            PorcentajeInasistenciaNoAutorizada TEXT NOT NULL DEFAULT '35'
        );
        CREATE TABLE IF NOT EXISTS Facturas (
            Id TEXT NOT NULL CONSTRAINT PK_Facturas PRIMARY KEY,
            IdTurno INTEGER NOT NULL,
            Prefijo TEXT NOT NULL,
            Numero INTEGER NOT NULL,
            Fecha TEXT NOT NULL,
            Placa TEXT NOT NULL,
            DatosJson TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_Facturas_IdTurno ON Facturas (IdTurno);
        CREATE UNIQUE INDEX IF NOT EXISTS IX_Facturas_Prefijo_Numero ON Facturas (Prefijo, Numero);
        CREATE TABLE IF NOT EXISTS TurnoCancelaciones (
            Id INTEGER NOT NULL CONSTRAINT PK_TurnoCancelaciones PRIMARY KEY AUTOINCREMENT,
            IdTurno INTEGER NOT NULL,
            NumeroTurno TEXT NULL,
            Observacion TEXT NOT NULL DEFAULT '',
            ServiciosJson TEXT NOT NULL,
            SaldoPendienteAnulado TEXT NOT NULL,
            FechaHoraCancelacionUtc TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_TurnoCancelaciones_IdTurno
            ON TurnoCancelaciones (IdTurno);
        CREATE INDEX IF NOT EXISTS IX_TurnoCancelaciones_FechaHoraCancelacionUtc_Id
            ON TurnoCancelaciones (FechaHoraCancelacionUtc, Id);
        CREATE TABLE IF NOT EXISTS PlantillasWhatsAppManual (
            Id INTEGER NOT NULL CONSTRAINT PK_PlantillasWhatsAppManual PRIMARY KEY AUTOINCREMENT,
            Tipo TEXT NOT NULL,
            Contenido TEXT NOT NULL,
            Activa INTEGER NOT NULL DEFAULT 1
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_PlantillasWhatsAppManual_Tipo
            ON PlantillasWhatsAppManual (Tipo);
        """);
    await scope.ServiceProvider.GetRequiredService<PrintAgentSchemaInitializer>().InitializeAsync();
    db.Database.ExecuteSqlRaw("""
        INSERT OR IGNORE INTO PlantillasWhatsAppManual (Tipo, Contenido, Activa)
        VALUES
            ('INGRESO', '🚘 *RECEPCIÓN DE VEHÍCULO*

        ¡Hola, {{NombreCliente}}! 👋 Te escribimos de {{NombreAutolavado}}.

        🔖 *Placa:* {{Placa}}
        🚗 *Marca:* {{Marca}}

        🧽 *Servicios autorizados*
        {{Servicios}}

        💰 *TOTAL A PAGAR: {{Total}}*
        🔐 *Código de retiro: {{CodigoRetiro}}*

        ¡Gracias por confiar en nosotros! ✨', 1),
            ('VEHICULO_LISTO', 'Hola, {{NombreCliente}}. Tu vehículo de placas {{Placa}} está listo para ser recogido.', 1),
            ('RECORDATORIO_FIN_JORNADA', '¡Hola, {{NombreCliente}}! 😊 Te escribimos de {{NombreAutolavado}}. Nuestra jornada de hoy está por terminar y tu vehículo de placas {{Placa}} aún está con nosotros. Cuando te sea posible, te agradecemos coordinar su recogida hoy. ¡Gracias por confiar en nosotros y que tengas una excelente noche! 🚗✨', 1)
        """);
    db.Database.OpenConnection();
    var hasAbsenceSetting = false;
    using (var configurationCommand = db.Database.GetDbConnection().CreateCommand())
    {
        configurationCommand.CommandText = "PRAGMA table_info(ConfiguracionNomina)";
        using var reader = configurationCommand.ExecuteReader();
        while (reader.Read())
            hasAbsenceSetting |= string.Equals(reader.GetString(1), "AplicarAjusteInasistencia", StringComparison.OrdinalIgnoreCase);
    }
    db.Database.CloseConnection();
    if (!hasAbsenceSetting)
        db.Database.ExecuteSqlRaw("ALTER TABLE ConfiguracionNomina ADD COLUMN AplicarAjusteInasistencia INTEGER NOT NULL DEFAULT 1");
    db.Database.ExecuteSqlRaw("""
        INSERT OR IGNORE INTO ConfiguracionNomina
            (Id, AplicarAjusteInasistencia, PorcentajeInasistenciaNoAutorizada)
        VALUES (1, 1, '35')
        """);
    using var command = db.Database.GetDbConnection().CreateCommand();
    command.CommandText = "PRAGMA table_info(Turnos)";
    db.Database.OpenConnection();
    var hasEmailColumn = false;
    using (var reader = command.ExecuteReader())
    {
        while (reader.Read())
            hasEmailColumn |= string.Equals(reader.GetString(1), "CorreoElectronico", StringComparison.OrdinalIgnoreCase);
    }
    if (!hasEmailColumn)
        db.Database.ExecuteSqlRaw("ALTER TABLE Turnos ADD COLUMN CorreoElectronico TEXT NULL");
    command.CommandText = "PRAGMA table_info(TurnoCancelaciones)";
    var hasCancellationObservationColumn = false;
    using (var reader = command.ExecuteReader())
    {
        while (reader.Read())
            hasCancellationObservationColumn |= string.Equals(reader.GetString(1), "Observacion", StringComparison.OrdinalIgnoreCase);
    }
    if (!hasCancellationObservationColumn)
        db.Database.ExecuteSqlRaw("ALTER TABLE TurnoCancelaciones ADD COLUMN Observacion TEXT NOT NULL DEFAULT ''");
    db.Database.CloseConnection();
    var cajaDiagnostics = await scope.ServiceProvider.GetRequiredService<CajaSchemaInitializer>().InitializeAsync();
    foreach (var diagnostic in cajaDiagnostics)
        app.Logger.LogWarning("Caja schema diagnostic: {Code}", diagnostic);
}

// Swagger siempre activo para pruebas
app.UseSwagger();
app.UseSwaggerUI();

// Redirigir raíz a Swagger
app.MapGet("/", () => Results.Redirect("/swagger"));

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }