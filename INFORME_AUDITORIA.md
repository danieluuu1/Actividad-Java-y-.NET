# Informe de AuditorÃ­a TÃ©cnica: APIs de IntegraciÃ³n Comisariato (Java y .NET)

**Autores:** Daniel Zambrano, Javier Artiles  
**Repositorio:** `https://github.com/danieluuu1/Actividad-Java-y-.NET`  
**Base de datos:** Microsoft SQL Server (`Comisariato`)  
**Alcance:** AuditorÃ­a integral de los 7 bloques (39 Ã­tems) sobre `comisariato-java/` (Spring Boot 3.5.8 + Spring JDBC + HikariCP) y `dotnet-api/` (ASP.NET Core 8 + ADO.NET `Microsoft.Data.SqlClient`), detecciÃ³n de hallazgos crÃ­ticos, aplicaciÃ³n de correcciones en cÃ³digo/configuraciÃ³n y validaciÃ³n en vivo contra SQL Server.

---

## 1. Resumen Ejecutivo

Durante la auditorÃ­a tÃ©cnica del repositorio `Actividad-Java-y-.NET` se evaluaron los 39 Ã­tems de control distribuidos en los bloques Aâ€“G. Si bien la implementaciÃ³n base presentaba una arquitectura sÃ³lida por capas (`Controller -> Service -> Repository`), ausencia de ORMs, manejo explÃ­cito de transacciones, reintentos ante deadlock (`1205`) y consultas parametrizadas, la verificaciÃ³n en cÃ³digo y ejecuciÃ³n real contra SQL Server permitiÃ³ detectar **hallazgos crÃ­ticos reales** que impedÃ­an el funcionamiento completo de `dotnet-api/` y dejaban incompleta la configuraciÃ³n del pool de conexiones en ambas APIs:

1. **Bloque A (A1â€“A5):** `dotnet-api/` no declaraba explÃ­citamente `Pooling=True`, `Max Pool Size`, `Connect Timeout` ni `Connection Lifetime` en `appsettings.json` / `appsettings.Development.json` / `appsettings.example.json`; en `comisariato-java/`, `application.yml` carecÃ­a de `max-lifetime` (A4) y `connection-test-query` (A5).
2. **Bloques C y E (`dotnet-api/`):** DesalineaciÃ³n entre `VentaRepository.cs` / `ProductoRepository.cs` / `SqlExceptionTranslator.cs` y los objetos reales de `02_objetos_api.sql` (`usp_RegistrarVenta` con parÃ¡metro `@Detalles` JSON, `usp_AnularVenta` sin `@EmpleadoID`, `vw_ProductosStockBajo` sin columna `Categoria`, y falta de mapeo para cÃ³digos SQL `51000`, `51004`, `51009`, `51022`).
3. **Base de datos (`02_objetos_api.sql`):** Falta de `SET ANSI_NULLS ON;` y `SET QUOTED_IDENTIFIER ON;` al inicio del script, lo que causaba que `usp_RegistrarVenta` se compilara con `uses_quoted_identifier = 0` al ejecutarse con `sqlcmd` sin `-I`, generando el error SQL `1934` (`QUOTED_IDENTIFIER`) al insertar en `DetalleVenta`.
4. **Entorno .NET (`global.json` y `Comisariato.Api.csproj`):** FijaciÃ³n estricta de SDK `8.0.428` sin `rollForward: "latestMajor"`.

Todos los hallazgos fueron corregidos en el repositorio y verificados mediante compilaciÃ³n, pruebas automatizadas en Java (44 ejecutadas: 42 aprobadas, 2 de integraciÃ³n omitidas sin `RUN_SQL_INTEGRATION=true`), pruebas HTTP en vivo de todos los endpoints en ambas APIs y diagnÃ³stico de conexiones con `sys.dm_exec_connections`.

---

## 2. Tabla Resumen de AuditorÃ­a (39 Ãtems)

> **Leyenda:** `Cumple` = cumplÃ­a desde el inicio | `Parcial â†’ Cumple` / `No cumple â†’ Cumple` = hallazgo detectado y corregido en esta auditorÃ­a.

### Bloque A: GestiÃ³n de conexiones

| # | Ãtem | Estado inicial | Estado final | Evidencia y verificaciÃ³n |
|---|---|---|---|---|
| **A1** | Pool activo en cadena de conexiÃ³n o configuraciÃ³n | Parcial (.NET implÃ­cito) | **Cumple** | Java: `spring.datasource.hikari` en `application.yml`. .NET: `Pooling=True;` explÃ­cito en `appsettings.json`, `appsettings.Development.json` y `appsettings.example.json`. |
| **A2** | `Max Pool Size` / `maximum-pool-size` explÃ­cito | Parcial (solo Java) | **Cumple** | Java: `maximum-pool-size: 10`. .NET: `Max Pool Size=10;` (justificaciÃ³n en SecciÃ³n 3). |
| **A3** | `Connection Timeout` / `connection-timeout` configurado | Parcial (solo Java) | **Cumple** | Java: `connection-timeout: 10000` (10 s). .NET: `Connect Timeout=10;` (10 s). |
| **A4** | `Connection Lifetime` / `max-lifetime` < timeout de inactividad SQL | No cumple | **Cumple** | Java: `max-lifetime: 1500000` (25 min = 1,500,000 ms). .NET: `Connection Lifetime=1500;` (25 min = 1,500 s). |
| **A5** | `connection-test-query` / validaciÃ³n al obtener conexiÃ³n | Parcial | **Cumple** | Java: `connection-test-query: SELECT 1` en `application.yml`. .NET: validaciÃ³n nativa de pool de `Microsoft.Data.SqlClient` + sonda activa `SELECT 1;` en `SqlServerHealthCheck.cs`. |
| **A6** | Cierre con `using` (C#) o `try-with-resources` / `JdbcTemplate` (Java) | Cumple | **Cumple** | .NET: `await using var connection = ...`, `await using var command = ...`, `await using var reader = ...` en `VentaService.cs`, `VentaRepository.cs` y `ProductoRepository.cs`. Java: `JdbcTemplate` gestiona adquisiciÃ³n/cierre seguro vÃ­a `DataSourceUtils`. |
| **A7** | Sin conexiones en campos de clase | Cumple | **Cumple** | NingÃºn servicio o repositorio almacena `Connection`/`SqlConnection` como campo; todas se crean por operaciÃ³n mediante `ISqlConnectionFactory` / `DataSource`. |
| **A8** | Sin fugas de conexiÃ³n (`sys.dm_exec_connections`) | Cumple | **Cumple** | Tras rÃ¡fagas de 20+ peticiones simultÃ¡neas a ambas APIs, `sys.dm_exec_connections` mostrÃ³ exactamente 1 sesiÃ³n agrupada para Java (`Microsoft JDBC Driver for SQL Server`, TCP 1434) y 1 sesiÃ³n agrupada para .NET (`Core Microsoft SqlClient Data Provider`). |

### Bloque B: Arquitectura y dependencias

| # | Ãtem | Estado | Evidencia |
|---|---|---|---|
| **B1** | Java 17+ / .NET 8 (LTS) | **Cumple** | `pom.xml` (`<java.version>17</java.version>`, compilado con JDK `21.0.8`); `Comisariato.Api.csproj` (`<TargetFramework>net8.0</TargetFramework>`) y `global.json` (`8.0.428` con `rollForward: "latestMajor"`). |
| **B2** | Spring Boot 3.x / ASP.NET Core Web API | **Cumple** | `spring-boot-starter-parent` `3.5.8` en `pom.xml`; `Microsoft.NET.Sdk.Web` en `Comisariato.Api.csproj`. |
| **B3** | Sin JPA/Hibernate ni Entity Framework | **Cumple** | Verificado en `pom.xml` (solo `spring-boot-starter-jdbc`) y `Comisariato.Api.csproj` (solo `Microsoft.Data.SqlClient`). |
| **B4** | Driver oficial (`mssql-jdbc` / `Microsoft.Data.SqlClient`) | **Cumple** | `com.microsoft.sqlserver:mssql-jdbc:13.2.1.jre11` y `Microsoft.Data.SqlClient` `5.2.2`. |
| **B5** | Capas separadas (`controller/service/repository`) | **Cumple** | Java: `controller/`, `service/`, `repository/`. .NET: `Controllers/`, `Services/`, `Repositories/`. |
| **B6** | DTOs (sin exponer entidades de BD) | **Cumple** | Java `record` (`VentaRequest`, `VentaResponse`, `ProductoResponse`, `MovimientoResponse`) y C# `sealed record` (`VentaRequest`, `VentaResponse`, `ProductoStockBajoResponse`, `MovimientoInventarioResponse`, `VentaEmpleadoResponse`, `AnularVentaResponse`). |
| **B7** | Credenciales fuera del cÃ³digo y `.example` incluido | **Cumple** | `application.yml` usa `${DB_URL}`, `${DB_USER}`, `${DB_PASSWORD}` + `application.yml.example`; .NET usa `Trusted_Connection=True` + `appsettings.example.json` + `.gitignore`. |

### Bloque C: Endpoints y contratos

| # | Ãtem | Estado inicial | Estado final | Evidencia en vivo |
|---|---|---|---|---|
| **C1** | `POST /api/ventas` â†’ `201` en Ã©xito | Parcial (fallaba en .NET y SQL `1934`) | **Cumple** | Java: `201` (`ventaId: 5`, `total: 2.53`). .NET: `201` (`ventaID: 4`, `total: 2.53`). |
| **C2** | `POST /api/ventas` â†’ `400` si falta campo | Cumple | **Cumple** | Java y .NET devuelven `400` con detalle de validaciÃ³n de campo (`numeroFactura` / `NumeroFactura`). |
| **C3** | `POST /api/ventas` â†’ `409` si `NumeroFactura` existe | Parcial (fallaba en .NET) | **Cumple** | Java y .NET devuelven `409` al reenviar la misma factura. |
| **C4** | `POST /api/ventas` â†’ `422` si stock insuficiente | Parcial (fallaba en .NET) | **Cumple** | Java y .NET devuelven `422` (`cantidad: 999999`) sin crear venta parcial. |
| **C5** | `POST /api/ventas/{id}/anular` â†’ `200`, `404`, `409` | Parcial (fallaba en .NET) | **Cumple** | Probado en ambas APIs: `200` al anular venta reciÃ©n creada, `409` al reintentar anularla, `404` para ID `999999`. |
| **C6** | `GET /api/productos/stock-bajo` â†’ `200` | Parcial (fallaba en .NET por columna `Categoria`) | **Cumple** | Ambas APIs devuelven `200` consultando `dbo.vw_ProductosStockBajo`. |
| **C7** | `GET /api/empleados/{id}/ventas` â†’ `200` y `404` | Cumple | **Cumple** | `200` para `empleadoId=1` y `404` para `empleadoId=9999` en ambas APIs. |
| **C8** | `GET /api/productos/{id}/movimientos` â†’ `200` | Cumple | **Cumple** | `200` con historial de entradas/salidas en `dbo.MovimientosInventario` para `productoId=1` (y `404` si no existe). |
| **C9** | `Total` no se envÃ­a en request de venta | Cumple | **Cumple** | Verificado en `VentaRequest.java` (y `fail-on-unknown-properties: true`) y `VentaRequest.cs`. |
| **C10** | Swagger funciona y documenta los 5 endpoints | Cumple | **Cumple** | Java: `/swagger-ui/index.html` y `/v3/api-docs` (`200`). .NET: `/swagger/v1/swagger.json` (`200`). |

### Bloque D: Transacciones

| # | Ãtem | Estado | Evidencia |
|---|---|---|---|
| **D1** | Capa de servicio abre transacciÃ³n en escritura | **Cumple** | Java: `@Transactional` en `VentaService.registrar` y `VentaService.anular`. .NET: `connection.BeginTransactionAsync(token)` en `VentaService.cs`. |
| **D2** | Rollback en caso de excepciÃ³n | **Cumple** | Java: rollback automÃ¡tico ante `RuntimeException` (`@Transactional`). .NET: `catch { await RollbackQuietlyAsync(transaction); throw; }`. Verificado en SQL Server: intentos con stock insuficiente (`422`) no dejaron registros en `dbo.Ventas`. |
| **D3** | Commit en caso de Ã©xito | **Cumple** | Java: commit implÃ­cito + log `afterCommit`. .NET: `await transaction.CommitAsync(token);`. Verificado en SQL Server con ventas `VentaID=4` y `VentaID=5` persistidas y posteriormente anuladas. |
| **D4** | Sin autocommit activo en escritura | **Cumple** | `DataSourceTransactionManager` en Java y `SqlTransaction` explÃ­cito en .NET deshabilitan autocommit durante la transacciÃ³n. |

### Bloque E: Manejo de errores y cÃ³digos HTTP

| # | Ãtem | Estado inicial | Estado final | Evidencia |
|---|---|---|---|---|
| **E1** | Manejador global de excepciones | Cumple | **Cumple** | Java: `@RestControllerAdvice` en `GlobalExceptionHandler.java`. .NET: `GlobalExceptionMiddleware.cs` registrado en `Program.cs`. |
| **E2** | Mapeo de excepciones custom a cÃ³digos HTTP | Parcial (.NET sin `51000`â€“`51022`) | **Cumple** | Java: `SqlErrorTranslator.java` + `GlobalExceptionHandler.java`. .NET: `SqlExceptionTranslator.cs` actualizado con `51000` (400), `51004` (404), `51009` (409), `51022` (422). |
| **E3** | Error 500 con mensaje controlado (sin stacktrace al cliente) | Cumple | **Cumple** | Java devuelve `ErrorResponse` genÃ©rico (`"Error interno. Consulte el registro del servidor."`); .NET devuelve RFC 7807 `ProblemDetails` sin stacktrace. |
| **E4** | Deadlock (`1205`) se reintenta una vez | Cumple | **Cumple** | Java: `@Retryable(retryFor=DeadlockException.class, maxAttempts=2, backoff=@Backoff(delay=1000))` validado en `TransactionRetryTest.java`. .NET: `PollyPolicies.cs` (`WaitAndRetryAsync(retryCount: 1, 1s)`). |
| **E5** | Errores logueados con nivel `ERROR` | Cumple | **Cumple** | Java: `log.error(...)` en `GlobalExceptionHandler.java` y `SqlErrorTranslator.java`. .NET: `_logger.LogError(...)` en `GlobalExceptionMiddleware.cs` (errores 500) y `VentaService.cs` (deadlock agotado). |

### Bloque F: Seguridad y configuraciÃ³n

| # | Ãtem | Estado | Evidencia |
|---|---|---|---|
| **F1** | Sin credenciales hardcodeadas en el repositorio | **Cumple** | Java usa `${DB_USER:}` y `${DB_PASSWORD:}`. .NET usa `Trusted_Connection=True` (autenticaciÃ³n integrada Windows, sin contraseÃ±as). `.gitignore` excluye `.env`. |
| **F2** | ContraseÃ±a leÃ­da de variable de entorno o archivo excluido | **Cumple** | `application.yml` lee `${DB_URL}`, `${DB_USER}`, `${DB_PASSWORD}`; `application-local.yml` estÃ¡ contemplado en `application.yml.example`. |
| **F3** | Todas las consultas usan parÃ¡metros (sin concatenaciÃ³n) | **Cumple** | Java: `JdbcTemplate` con placeholders `?`. .NET: `SqlCommand.Parameters.Add(...)` con `SqlDbType` explÃ­cito. |
| **F4** | Sin `SELECT *` en consultas crÃ­ticas | **Cumple** | Todas las consultas en `VentaRepository` y `ProductoRepository` (Java y .NET) listan explÃ­citamente las columnas requeridas. |

### Bloque G: DocumentaciÃ³n y observabilidad

| # | Ãtem | Estado | Evidencia |
|---|---|---|---|
| **G1** | Swagger funcionando y documentado | **Cumple** | Java: `/swagger-ui/index.html` (`200`). .NET: `/swagger` (`200`). |
| **G2** | Logging `INFO` en operaciones exitosas | **Cumple** | SLF4J (`log.info`) en `VentaService.java` / `ProductoService.java`; `ILogger<T>` (`_logger.LogInformation`) en `VentaService.cs` / `ProductoService.cs`. |
| **G3** | Logging `ERROR` en fallos | **Cumple** | Verificado en logs reales de `.NET` (`fail: Comisariato.Api.Infrastructure.GlobalExceptionMiddleware`) y Java (`ERROR ... GlobalExceptionHandler`). |
| **G4** | Health check responde `200` | **Cumple** | Java: `GET /actuator/health` â†’ `200 {"status":"UP"}`. .NET: `GET /health` â†’ `200 {"status":"Healthy", ...}`. |
| **G5** | `README.md` explica arranque, credenciales y endpoints | **Cumple** | Documentado en `README.md`, `comisariato-java/README.md` y `dotnet-api/README.md`. |

---

## 3. JustificaciÃ³n de ParÃ¡metros del Pool y DiagnÃ³stico con `sys.dm_exec_connections`

### 3.1 JustificaciÃ³n de valores configurados (Bloque A2â€“A5)

- **TamaÃ±o mÃ¡ximo del pool (`Max Pool Size = 10` / `maximum-pool-size: 10`):** Para dos microservicios locales/acadÃ©micos contra una instancia Ãºnica de SQL Server (`Comisariato`), un lÃ­mite de **10 conexiones por API** (20 en total en pico concurrente) evita la saturaciÃ³n de workers y memoria de SQL Server (a diferencia del default 100 de ADO.NET), manteniendo suficiente paralelismo para peticiones concurrentes de facturaciÃ³n y consulta.
- **Timeout de conexiÃ³n (`Connect Timeout = 10` s / `connection-timeout: 10000` ms):** Es coherente con una red local o LAN empresarial (<5 ms de latencia), permitiendo tolerar breves picos de contenciÃ³n sin bloquear indefinidamente hilos HTTP de Tomcat o Kestrel.
- **Tiempo de vida mÃ¡ximo (`Connection Lifetime = 1500` s / `max-lifetime: 1500000` ms = 25 min):** Se configura por debajo del valor tÃ­pico de reciclaje/inactividad del servidor o firewall (30 min = 1800 s). Esto garantiza que el pool retire y renueve proactivamente las conexiones antes de que SQL Server o la red las cierren de forma abrupta, previniendo errores transitorios en caliente.
- **ValidaciÃ³n al obtener conexiÃ³n (`connection-test-query: SELECT 1` en Java / validaciÃ³n de pool + `SqlServerHealthCheck` en .NET):** Asegura que ninguna conexiÃ³n rota sea entregada a una transacciÃ³n de negocio.

### 3.2 Evidencia con `sys.dm_exec_connections` (A8)

Tras ejecutar los flujos completos y rÃ¡fagas de 20 peticiones `GET` consecutivas contra ambas APIs activas simultÃ¡neamente, la consulta DMV sobre SQL Server arrojÃ³:

```sql
SELECT c.session_id, c.net_transport, s.program_name, c.num_reads, c.num_writes
FROM sys.dm_exec_connections c
JOIN sys.dm_exec_sessions s ON c.session_id = s.session_id
WHERE s.is_user_process = 1;
```

| `session_id` | `net_transport` | `program_name` | `num_reads` | `num_writes` | InterpretaciÃ³n |
|---|---|---|---|---|---|
| 73 | TCP (puerto 1434) | `Microsoft JDBC Driver for SQL Server` | 160 | 161 | Pool HikariCP reutilizando **1 sola conexiÃ³n** para todas las peticiones Java. |
| 74 | Shared memory | `Core Microsoft SqlClient Data Provider` | 60 | 61 | Pool ADO.NET reutilizando **1 sola conexiÃ³n** para todas las peticiones .NET. |

El nÃºmero de conexiones no crece con cada request, demostrando ausencia total de fugas de conexiÃ³n.

---

## 4. Hallazgos CrÃ­ticos y Correcciones Aplicadas (Antes vs. DespuÃ©s)

### Hallazgo 1: DesalineaciÃ³n de `dotnet-api` con los objetos SQL de `02_objetos_api.sql`
- **Problema e impacto:** En `dotnet-api/Repositories/VentaRepository.cs` se llamaba a `usp_RegistrarVenta` con `@ProductoID, @Cantidad, @VentaID OUTPUT`, y a `usp_AnularVenta` con `@EmpleadoID`; `ProductoRepository.cs` consultaba una columna inexistente `Categoria` en `vw_ProductosStockBajo`; y `SqlExceptionTranslator.cs` no mapeaba `51000`, `51004`, `51009` ni `51022`. En producciÃ³n, **todas** las ventas, anulaciones y consultas de stock bajo en .NET fallaban con **HTTP 500**.
- **CÃ³digo antes (`VentaRepository.cs`):**
  ```csharp
  command.Parameters.Add("@ProductoID", SqlDbType.Int).Value = request.ProductoID;
  command.Parameters.Add("@Cantidad", SqlDbType.Int).Value = request.Cantidad;
  var ventaIdParameter = command.Parameters.Add("@VentaID", SqlDbType.Int);
  ventaIdParameter.Direction = ParameterDirection.Output;
  await command.ExecuteNonQueryAsync(cancellationToken);
  ```
- **SoluciÃ³n aplicada:** Se serializÃ³ el detalle como JSON en `@Detalles` y se leyÃ³ el `VentaID` retornado por `ExecuteScalarAsync`; se eliminÃ³ `@EmpleadoID` de la llamada a `usp_AnularVenta`; se alineÃ³ `ProductoStockBajoResponse` y `ProductoRepository.cs` con las 6 columnas reales de `vw_ProductosStockBajo`; y se agregaron los cÃ³digos `51000`â€“`51022` a `SqlExceptionTranslator.cs`.

### Hallazgo 2: `QUOTED_IDENTIFIER OFF` en procedimientos almacenados (`02_objetos_api.sql`)
- **Problema e impacto:** Al ejecutar `02_objetos_api.sql` vÃ­a `sqlcmd` sin `-I`, `usp_RegistrarVenta` y `usp_AnularVenta` quedaban compilados con `uses_quoted_identifier = 0`. Al insertar en `dbo.DetalleVenta` (que posee columna calculada `SubtotalLinea`), SQL Server abortaba con **error 1934**, provocando **HTTP 500** tanto en Java como en .NET.
- **SoluciÃ³n aplicada:** Se agregaron `SET ANSI_NULLS ON;` y `SET QUOTED_IDENTIFIER ON;` al encabezado de `comisariato-java/database/02_objetos_api.sql` y se re-aplicÃ³ el script verificando `uses_quoted_identifier = 1`.

### Hallazgo 3: ConfiguraciÃ³n incompleta del pool de conexiones en .NET y Java
- **Problema e impacto:** `.NET` dependÃ­a de valores por defecto implÃ­citos (Max Pool Size 100, sin `Connection Lifetime`) y Java omitÃ­a `max-lifetime` y `connection-test-query`, exponiendo a errores de conexiÃ³n obsoleta tras periodos de inactividad.
- **SoluciÃ³n aplicada:** Se configuraron explÃ­citamente `Pooling=True;Max Pool Size=10;Connect Timeout=10;Connection Lifetime=1500;` en `dotnet-api/appsettings*.json` y `max-lifetime: 1500000` + `connection-test-query: SELECT 1` en `comisariato-java/java-api/src/main/resources/application.yml*`.

---

## 5. ReflexiÃ³n TÃ©cnica Final

**1. Â¿Por quÃ© es crÃ­tica la gestiÃ³n explÃ­cita del pool de conexiones en APIs empresariales?**  
Abrir y cerrar conexiones TCP/TDS contra SQL Server en cada peticiÃ³n HTTP introduce una sobrecarga significativa de handshake, autenticaciÃ³n y asignaciÃ³n de memoria en ambos extremos. El pool de conexiones resuelve este cuello de botella reutilizando sesiones ya autenticadas; sin embargo, dejar sus parÃ¡metros en valores por defecto es un riesgo silencioso en producciÃ³n. Un `Max Pool Size` sin acotar (como 100 por instancia en ADO.NET) puede agotar rÃ¡pidamente el lÃ­mite de conexiones de SQL Server si la API escala horizontalmente a mÃºltiples rÃ©plicas. Del mismo modo, omitir `max-lifetime` o `Connection Lifetime` por debajo del timeout de inactividad del servidor o balanceador provoca que el pool entregue conexiones cerradas en silencio, generando fallos intermitentes en horas de bajo trÃ¡fico. La verificaciÃ³n mediante `sys.dm_exec_connections` es indispensable para confirmar empÃ­ricamente que el patrÃ³n `using` / `try-with-resources` devuelve las conexiones al pool y que la huella de sesiones permanece estable bajo carga.

**2. Â¿QuÃ© impacto tienen las transacciones explÃ­citas y la traducciÃ³n de errores SQL en la integridad del negocio?**  
En operaciones financieras como el registro o la anulaciÃ³n de una venta, una falla a mitad del proceso (por ejemplo, stock insuficiente en el segundo producto o una violaciÃ³n de clave Ãºnica en `NumeroFactura`) dejarÃ­a datos corruptos o inventario descuadrado si se ejecutara con autocommit activo. Encapsular el flujo dentro de `@Transactional` (Java) o `SqlTransaction` (.NET) garantiza la propiedad ACID: ante cualquier excepciÃ³n se ejecuta `rollback` limpio y nada queda a medias. A su vez, la traducciÃ³n estructurada de errores SQL (`SqlErrorTranslator` / `SqlExceptionTranslator`) hacia excepciones de dominio (`NotFoundException`, `ConflictException`, `BusinessRuleException`) y respuestas HTTP semÃ¡nticas (`404`, `409`, `422`) evita filtrar detalles internos o stacktraces al cliente (HTTP `500`), mientras que el reintento Ãºnico por fuera de la transacciÃ³n (`@Retryable` / Polly) permite absorber deadlocks transitorios (`1205`) de forma transparente.

**3. Â¿QuÃ© aprendizajes deja auditar e implementar el mismo contrato en Java (Spring Boot) y .NET 8 (ASP.NET Core)?**  
Comparar ambos ecosistemas demuestra que los principios de ingenierÃ­a son idÃ©nticos aunque cambien las abstracciones. Spring Boot resuelve transacciones y reintentos de forma declarativa mediante proxies AOP (`@Transactional`, `@Retryable`) y `JdbcTemplate`, mientras que ASP.NET Core con ADO.NET puro favorece un control explÃ­cito y predecible (`BeginTransactionAsync`, `CommitAsync`, polÃ­ticas `Polly`). La auditorÃ­a tambiÃ©n evidenciÃ³ que dos implementaciones pueden compilar y pasar pruebas unitarias con mocks y aun asÃ­ fallar contra la base de datos real si existen desalineaciones de contratos de procedimientos almacenados, columnas de vistas o opciones de sesiÃ³n (`QUOTED_IDENTIFIER`). Por ello, la validaciÃ³n integrada contra el motor real y la observaciÃ³n mediante vistas de sistema (DMV) y logs estructurados son pasos irremplazables antes de liberar cualquier servicio a producciÃ³n.

---

## 6. Ãndice de Evidencias (Capturas Organizadas por Bloque)

Las capturas de respaldo generadas durante la auditorÃ­a se encuentran organizadas en [`evidencias_auditoria/`](./evidencias):

- **Bloque A (`evidencias_auditoria/Bloque_A/`):**
  - [`A1_A5_pool_config_java_dotnet.png`](./evidencias_auditoria/Bloque_A/A1_A5_pool_config_java_dotnet.png)
  - [`A6_A7_using_y_sin_campos_conexion.png`](./evidencias_auditoria/Bloque_A/A6_A7_using_y_sin_campos_conexion.png)
  - [`A8_dmv_sys_dm_exec_connections.png`](./evidencias_auditoria/Bloque_A/A8_dmv_sys_dm_exec_connections.png)
- **Bloque B (`evidencias_auditoria/Bloque_B/`):**
  - [`B1_versiones_java_dotnet.png`](./evidencias_auditoria/Bloque_B/B1_versiones_java_dotnet.png)
  - [`B2_B4_dependencias_pom_csproj.png`](./evidencias_auditoria/Bloque_B/B2_B4_dependencias_pom_csproj.png)
  - [`B5_estructura_capas.png`](./evidencias_auditoria/Bloque_B/B5_estructura_capas.png)
  - [`B6_C9_dtos_sin_total.png`](./evidencias_auditoria/Bloque_B/B6_C9_dtos_sin_total.png)
  - [`B7_F1_F2_plantillas_y_gitignore.png`](./evidencias_auditoria/Bloque_B/B7_F1_F2_plantillas_y_gitignore.png)
- **Bloque C (`evidencias_auditoria/Bloque_C/`):**
  - [`C1_C4_post_ventas_dotnet.png`](./evidencias_auditoria/Bloque_C/C1_C4_post_ventas_dotnet.png)
  - [`C1_C4_post_ventas_java.png`](./evidencias_auditoria/Bloque_C/C1_C4_post_ventas_java.png)
  - [`C5_anular_venta_200_409_404.png`](./evidencias_auditoria/Bloque_C/C5_anular_venta_200_409_404.png)
  - [`C6_C8_consultas_stock_ventas_movimientos.png`](./evidencias_auditoria/Bloque_C/C6_C8_consultas_stock_ventas_movimientos.png)
  - [`C10_swagger_dotnet.png`](./evidencias_auditoria/Bloque_C/C10_swagger_dotnet.png)
  - [`C10_swagger_java.png`](./evidencias_auditoria/Bloque_C/C10_swagger_java.png)
- **Bloque D (`evidencias_auditoria/Bloque_D/`):**
  - [`D1_D4_transacciones_java.png`](./evidencias_auditoria/Bloque_D/D1_D4_transacciones_java.png)
  - [`D2_D3_commit_rollback_sqlserver.png`](./evidencias_auditoria/Bloque_D/D2_D3_commit_rollback_sqlserver.png)
- **Bloque E (`evidencias_auditoria/Bloque_E/`):**
  - [`E1_E3_manejador_global_y_mapeo.png`](./evidencias_auditoria/Bloque_E/E1_E3_manejador_global_y_mapeo.png)
  - [`E4_retry_deadlock_1205.png`](./evidencias_auditoria/Bloque_E/E4_retry_deadlock_1205.png)
- **Bloque F (`evidencias_auditoria/Bloque_F/`):**
  - [`F3_F4_consultas_parametrizadas_sin_select_star.png`](./evidencias_auditoria/Bloque_F/F3_F4_consultas_parametrizadas_sin_select_star.png)
- **Bloque G (`evidencias_auditoria/Bloque_G/`):**
  - [`G1_swagger_dotnet.png`](./evidencias_auditoria/Bloque_G/G1_swagger_dotnet.png)
  - [`G1_swagger_java.png`](./evidencias_auditoria/Bloque_G/G1_swagger_java.png)
  - [`G2_G3_logs_info_y_error.png`](./evidencias_auditoria/Bloque_G/G2_G3_logs_info_y_error.png)
  - [`G4_health_dotnet.png`](./evidencias_auditoria/Bloque_G/G4_health_dotnet.png)
  - [`G4_health_java.png`](./evidencias_auditoria/Bloque_G/G4_health_java.png)
  - [`G5_readme_documentacion.png`](./evidencias_auditoria/Bloque_G/G5_readme_documentacion.png)
