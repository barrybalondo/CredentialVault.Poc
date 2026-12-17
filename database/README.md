# SQL Server deployment

Use the same scripts for POC, development and production. **New database** — run 001, then 002, then configure the application account. **Existing database** — run only the new numbered changes approved for that database. Never replay initialization.

## Before running scripts

- Use SSMS with a DBA or deployment account. Select the dedicated, writable application database. Keep the app stopped, run one deployment at a time and use a new query window with autocommit enabled.
- Have two distinct administrator email addresses and the application's SQL or Windows login name ready. For a new SQL login, obtain a strong password through your approved secret store. Enter values only in private copies. Never save credentials to Git or deployment logs.
- Confirm the server and database before execution. Back up any existing database and its matching vault keys before changes.

```sql
SELECT SERVERPROPERTY('ServerName') AS [ServerName], DB_NAME() AS [DatabaseName];
```

## First installation

Run each complete file once, in this order. The only values to edit in these four files are the two admin addresses.

| Order | File | Purpose |
| --- | --- | --- |
| 1 | [001 · Create schema](001_Initialization/Deploy/001_CreateSchema.sql) | Create Identity and vault tables, indexes, audit storage and the fixed retention procedure. Requires an empty database. |
| 2 | [001 · Configure permissions](001_Initialization/Deploy/002_ConfigurePermissions.sql) | Create the restricted `VaultRuntime` database role. |
| 3 | [001 · Insert initial users](001_Initialization/Deploy/003_InsertInitialUsers.sql) | Replace the two `NULL` values at the top with `N'first@example.test'` and `N'second@example.test'` using your addresses. Creates pending administrators and personal vaults. |
| 4 | [002 · Create environment lookup](002_CredentialEnvironments/Deploy/001_CreateEnvironmentLookup.sql) | Add Prod and Dev, validate credential environment names and grant read access. |

The two admin accounts sign in to the website. The separate runtime account below connects the application to SQL Server.

## Configure application access

First identify the account SQL Server will see. Choose **one** login option. Run a login creation script only if the DBA needs to provision a new server login. Neither script changes server authentication mode or server roles.

| Authentication | Identity | New login only, in `master` |
| --- | --- | --- |
| Integrated, IIS and SQL on the same machine | Local pool identity, for example `IIS APPPOOL\CredentialVault` | [Create Windows login](Security/002_CreateWindowsLogin.sql) |
| Integrated, domain service account | The Windows identity set in IIS → Application Pools → Advanced Settings → Identity, for example `DOMAIN\svc_CredentialVault` | [Create Windows login](Security/002_CreateWindowsLogin.sql) |
| SQL Server authentication | Dedicated SQL login, for example `CredentialVaultApp`. Requires Mixed Mode. | [Create SQL login](Security/001_CreateSqlLogin.sql) |

For remote SQL Server, a default IIS pool on a domain-joined web server normally connects as the web server's machine account (`DOMAIN\WEBSERVER$`). Prefer a dedicated domain service identity for isolation. Confirm the actual login with the DBA. A custom service account also needs [Windows folder permissions](../tools/README.md#choose-who-gets-access).

1. If creating a login, set `@LoginName` at the top of the chosen file, for example `N'CredentialVaultApp'`. For SQL authentication also supply `@Password` privately. Double embedded single quotes in SQL strings. Use the DBA's secure provisioning process instead if query text is captured.
2. **Switch back to the application database.** Run [Configure database user](Security/003_ConfigureDatabaseUser.sql) with the same `@LoginName`. Leave `@UserName` null to reuse an existing mapping or use the login name. This step grants `VaultRuntime` membership. If the DBA has already mapped the account and assigned the role, go directly to verification.
3. Connect as the actual runtime identity and run [Verify access](Security/004_VerifyAccess.sql). Check the target and identity. Expect `InVaultRuntime = 1`, `CanCreateTables = 0` and `CanPurgeExpiredAudit = 1`. Review any extra rights with the DBA. The scripts leave existing access in place.

| Objects | Expected effective permissions |
| --- | --- |
| AspNetRoles, AspNetRoleClaims, AspNetUserClaims, AspNetUserLogins, CredentialEnvironment | SELECT |
| AspNetUsers | SELECT, INSERT, UPDATE |
| AspNetUserRoles | SELECT, INSERT, DELETE |
| AspNetUserTokens, Vault, VaultMember, Credential | SELECT, INSERT, UPDATE, DELETE |
| AuditEvent | SELECT, INSERT |
| PurgeExpiredAudit | EXECUTE only. Removes audit rows older than one year. |

### Connection string

Set `ConnectionStrings:Vault` in the private deployment. Substitute the server and database name. The examples use a trusted SQL certificate.

**Integrated Security** uses the application's Windows identity.

```text
Server=sql.example.test;Database=CredentialVault;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;
```

**SQL Server authentication** uses the server login and its password. Omit Integrated Security.

```text
Server=sql.example.test;Database=CredentialVault;User ID=CredentialVaultApp;Password=<from secret store>;Encrypt=True;TrustServerCertificate=False;
```

Use a connection string builder for passwords containing separators or quotes. Escape JSON values when editing settings manually. Start the application, check delivery of both invitations, sign in and verify that a test credential remains accessible after a restart.

## Future changes and retry

Keep released folders fixed. Put the next feature in `003_Description/Deploy/` and its reversal in the corresponding `Rollback/` folder. Number files inside each folder from 001. Each new change owns only its objects and preserves earlier data. Keep initial seeding out of later deployments.

The DBA records completed files in the normal release record. Stop on the first error. Inspect the failed step in SSMS, check for an open transaction after cancellation and resolve the cause. Retry only the failed file once its changes are confirmed absent. Earlier files commit independently.

## Rollback

Stop the application. Verify the backup and target, then undo only the latest applicable change. Set `@ConfirmDatabase` to the exact selected database name in a private copy. Never run every file recursively.

- [Undo 002](002_CredentialEnvironments/Rollback/001_RollbackCredentialEnvironments.sql) removes the environment lookup, index and foreign key. Credential text stays intact. Customized choices require a corrective script or restore. Reapply 002 before restarting this app version.
- [Undo 001](001_Initialization/Rollback/001_RollbackInitialization.sql) removes a new installation **before first use only**. Undo 002 first. Verify and remove any `VaultRuntime` members with `ALTER ROLE VaultRuntime DROP MEMBER [YourDatabaseUser];`. If seeded, confirm both original addresses in the rollback script. Existing logins and database users remain. Never use this as a reset for a working vault.

If a rollback would discard business data, use a reviewed corrective script or a tested restore with the corresponding protected key files. A failed rollback guard is a reason to stop and review the database.
