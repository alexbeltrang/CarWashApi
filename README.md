# CarWash API

## Actualizar entrada en proceso

Publicar API y escritorio coordinadamente. `POST /api/Turnos/{id}/entrada`
usa sesion Bearer, `IdOperacion`, `Confirmar`, `IdCaja` y `RevisionEsperada`
del resumen de la caja del turno. Devuelve `CajaResultadoOperacion` (HTTP 200).
Los importes `Valor` y `ValorBaseComision` son cadenas invariantes, sin separador
de miles y con hasta dos decimales. El ejemplo sintetico esta en `Carwash.API.http`.

La operacion actualiza datos, tipo, servicios e importes en una sola transaccion,
con auditoria antes/despues y avance de revision. Conserva placa, operario,
porcentaje asignado, pagos y estados; recalcula la comision si cambia el dato
financiero. Las bajas de servicios conservan su historial. Caja cerrada/en revision,
turno finalizado/cancelado, nomina pagada, factura o comprobante entregado bloquean
la actualizacion. Si hay pagos, solo se permiten cambios de contacto/datos sin
modificar tipo, servicios ni importes. Se valida el catalogo del tipo seleccionado.
Un comprobante de ingreso no entregado no bloquea la edicion: su consulta muestra
los datos actuales del mismo turno. Las impresiones pendientes, en curso o inciertas
si bloquean; las ya enviadas o fallidas se conservan como historial, sin reenvio
automatico. La respuesta indica `requiereNuevaCopia` cuando existe comprobante;
el escritorio avisa que el papel anterior no cambia y permite solicitar una nueva
copia desde Comprobante y retiro. No se crean turnos ni cobros al actualizar.

Un reintento conserva UUID y payload; consulta/reproduce la misma operacion,
sin una segunda escritura. UUID reutilizado con otros datos devuelve
`IDEMPOTENCY_CONFLICT`; revision obsoleta devuelve `STALE_SUMMARY` sin cambios.
`PUT /api/Turnos/{id}/EnProceso` permanece bloqueado: no habilitarlo ni eliminar
`CajaLegacyWrite` como solucion. No requiere migracion de esquema adicional.

## Impresora predeterminada de Windows

La API usa la impresora predeterminada de Windows del usuario que ejecuta el
proceso, en el equipo servidor, no la del celular. Printing:Enabled debe ser
true; Printing:PrinterName se conserva por compatibilidad pero ya no selecciona
la impresora. La configuracion externa se lee desde
%ProgramData%\SplashCar\printing.json al iniciar la API.

Cada nueva solicitud de ingreso, recibo o factura guarda el nombre de la
predeterminada actual. Cambiar la predeterminada no requiere reiniciar la API
y solo afecta solicitudes nuevas; los trabajos existentes conservan su destino
y no se reenvian automaticamente. Sin predeterminada valida, la solicitud
devuelve 503 PRINTER_UNAVAILABLE. La impresion deshabilitada devuelve
503 PRINT_NOT_CONFIGURED.

Printing:PaperWidthMm limita el papel y el contenido a 60 mm (6 cm) por defecto;
admite 58, 60 u 80. El ancho fisico es el menor entre el solicitado y ese limite.
Las solicitudes admiten anchoMm 58, 60 u 80, con 60 por defecto; el ingreso
automatico usa el ancho configurado. Los clientes que todavia solicitan 80 mm
imprimen dentro de 60 mm sin actualizar el celular. El campo anchoMm del trabajo
conserva el ancho solicitado para mantener la idempotencia de los recibos.
El controlador selecciona papel del ancho efectivo o crea un formato personalizado
si no existe, con margenes y ajuste de lineas. La impresora debe admitir ese papel;
configurar tambien el rollo y las guias fisicas. No se cambia la impresora
predeterminada. Reiniciar la API para aplicar cambios de PaperWidthMm.

El campo impresora de la respuesta informa el destino seleccionado; SUBMITTED
indica entrega a la cola de Windows, no confirmacion de salida fisica. En IIS
o servicios de Windows, la predeterminada debe estar disponible para la cuenta
que ejecuta la API. Seleccionar la termica como predeterminada antes de probar.

## Reporte de ventas y sesiones temporales

Ventas representa cobros de TurnosMovimientos, incluidos parciales y Credito.
GET /api/Reportes/Ventas requiere fechaInicial/fechaFinal en yyyy-MM-dd y acepta
idFormaPago, idOperario, placa completa e idTipoVehiculo opcionales por AND.
Periodo por fecha del cobro, inclusivo en dias de la zona operativa. Resumen
global (cantidad e importe decimal textual), detalle descendente por fecha/id,
pageSize 50 por defecto (maximo 200) y nextCursor opaco ligado a criterios.
GET /api/Reportes/Ventas/Filtros recibe solo fechas y devuelve catalogos completos
independientes del periodo, sin operarios/tipos eliminados. FormaPago no tiene
indicador de eliminacion. Los combos muestran nombres y envian IDs internamente;
los cobros historicos permanecen consultables. No altera datos ni calcula desde servicios.
Las paginas son vivas; no hay snapshot entre peticiones.

Ambos GET y los GET raiz, {id} y GetHistoricoMovimientos de
/api/TurnosMovimientos requieren Bearer y Administrador actual en base.
Ausente/invalido/vencido/revocado: 401 SESSION_REQUIRED; perfil sin permiso: 403
ADMIN_REQUIRED. Datos invalidos: 400; fuente indisponible o esencial invalida:
503; errores inesperados: 500. ProblemDetails seguro y Cache-Control: no-store.
No cambian contratos/permisos de escrituras ni la fecha de ingreso del historico.

POST /api/Auth/login conserva cifrado y respuesta previa; agrega accessToken,
tokenType=Bearer, expiresAt e idleTimeoutSeconds a login valido. Credencial
aleatoria, solo hash en memoria del servidor, sin JWT ni refresh token.
POST /api/Auth/logout con Bearer canonico devuelve 204 incluso si ya no existe;
sin credencial o malformada devuelve 401. Reiniciar proceso invalida sesiones.
No guardar tokens/contrasenas en disco ni logs; clientes requieren reingreso.

Sesiones de 9 horas desde cada login, sin vencimiento por inactividad ni renovacion
por uso. No se cierran otros usuarios. La app comparte su login general con Ventas
y cierra toda la sesion al vencer. Configuracion no secreta (seccion Session):
AbsoluteLifetimeHours=9, MaxSessions=10000. IdleTimeoutMinutes se conserva pero
no controla vencimiento; idleTimeoutSeconds=32400 informa la duracion absoluta
por compatibilidad. BusinessTimeZoneId usa zona local del
servidor si se omite; identificador valido, sin migrar fechas locales existentes
a UTC. X-Server-Date informa dia operativo en login/reporte. No activar
SensitiveDataLogging ni registro de cuerpos/URLs con placas.

Actualizar API, escritorio y APK coordinadamente: clientes anteriores reciben
401 en historicos, sin excepciones por version. Probar primero en entorno aislado;
la documentacion de Mobile contiene quickstart y gates reproducibles. HTTPS con
certificado confiable recomendado; HTTP privado permite interceptar credenciales.
No desactivar TLS ni exponer la API publicamente. Esto no es una auditoria global.

## Configuración de correo electrónico

WhatsApp es un canal adicional e independiente del correo. La app actualizada
solicita POST api/Turnos/{idTurno}/notificacion-whatsapp solo tras confirmar turno
y servicios; GET consulta estado y POST reintentar no registra otro turno.
WhatsApp:Enabled es false por defecto. Sin configuracion completa devuelve
NOT_CONFIGURED sin llamar a Meta; no basta con instalar el APK para enviar.
Configurar exclusivamente en servidor las claves WhatsApp del ejemplo, nunca
tokens en Git o logs. AppSecret valida X-Hub-Signature-256 del webhook; el token
WebhookVerifyToken solo verifica el challenge y no reemplaza esa firma.
Guia de alta y plantilla: specs/004-confirmacion-whatsapp/quickstart.md en Mobile.
No publicar toda la API en Internet para recibir webhooks: usar una entrada HTTPS
restringida a /api/webhooks/whatsapp. Esta revision no despliega ni envia mensajes reales.

La API puede notificar la recepción de un vehículo usando SMTP. Las
credenciales deben configurarse únicamente en el servidor (por ejemplo, con
variables de entorno o el almacén de secretos de IIS), nunca en el APK ni en
Git. Use `appsettings.example.json` como referencia sin colocar allí valores
reales.

Configuración requerida:

Para Gmail, use estos valores:

- `Email:Host`: `smtp.gmail.com`
- `Email:Port`: `587`
- `Email:Username`: la cuenta Gmail emisora
- `Email:Password`: contraseña de aplicación de Google, no la contraseña normal
- `Email:FromAddress`: la misma cuenta Gmail emisora
- `Email:FromName`: `CarWash`
- `Email:EnableSsl`: `true`
- `Email:MaxAttempts`: `3`

La cuenta debe tener la verificación en dos pasos habilitada y una contraseña
de aplicación creada en la configuración de seguridad de Google. Configure los
valores sensibles en el servidor mediante variables de entorno de ASP.NET Core,
sin guardarlos en `appsettings.json` ni en Git:

```powershell
[Environment]::SetEnvironmentVariable("Email__Username", "alexbeltrangarz@gmail.com", "Machine")
[Environment]::SetEnvironmentVariable("Email__Password", "CONTRASENA_DE_APLICACION", "Machine")
[Environment]::SetEnvironmentVariable("Email__FromAddress", "alexbeltrangarz@gmail.com", "Machine")
```

Después de configurar las variables, reinicie el proceso o el sitio de IIS.
No comparta la contraseña de aplicación por chat ni la incluya en capturas.

El correo contiene los datos del ingreso confirmado y no se envía si el correo
del cliente es inválido.

Endpoints:

- `POST /api/Turnos/{idTurno}/notificacion-email`
- `GET /api/Turnos/{idTurno}/notificacion-email`
- `POST /api/Turnos/{idTurno}/notificacion-email/reintentar`

La tabla `EmailNotifications` se crea automáticamente al iniciar la API. Para
instalaciones existentes también puede ejecutarse
`Migrations/202610290002_AddEmailNotifications.sql` sobre la base configurada
en `ConnectionStrings:DefaultConnection`. No se deben enviar correos reales
desde pruebas automatizadas.
