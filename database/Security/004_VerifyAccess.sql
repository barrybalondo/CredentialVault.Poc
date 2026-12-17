-- Connect to the vault database as the app account. This script only checks access.
-- Expect VaultRuntime membership and audit cleanup access. Creating tables should be denied.
SELECT
    DB_NAME() AS [DatabaseName],
    SUSER_SNAME() AS [LoginName],
    USER_NAME() AS [DatabaseUser],
    IS_ROLEMEMBER(N'VaultRuntime') AS [InVaultRuntime],
    HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CREATE TABLE') AS [CanCreateTables],
    HAS_PERMS_BY_NAME(N'dbo.PurgeExpiredAudit', 'OBJECT', 'EXECUTE') AS [CanPurgeExpiredAudit];

-- Compare these permissions with the table in the database guide.
SELECT
    T.[Name] AS [TableName],
    HAS_PERMS_BY_NAME(T.[Name], 'OBJECT', 'SELECT') AS [CanRead],
    HAS_PERMS_BY_NAME(T.[Name], 'OBJECT', 'INSERT') AS [CanInsert],
    HAS_PERMS_BY_NAME(T.[Name], 'OBJECT', 'UPDATE') AS [CanUpdate],
    HAS_PERMS_BY_NAME(T.[Name], 'OBJECT', 'DELETE') AS [CanDelete]
FROM (VALUES
    (N'dbo.AspNetUsers'), (N'dbo.AspNetRoles'), (N'dbo.AspNetUserRoles'),
    (N'dbo.AspNetUserClaims'), (N'dbo.AspNetRoleClaims'), (N'dbo.AspNetUserLogins'),
    (N'dbo.AspNetUserTokens'), (N'dbo.Vault'), (N'dbo.VaultMember'), (N'dbo.Credential'),
    (N'dbo.CredentialEnvironment'), (N'dbo.AuditEvent')
) AS T ([Name])
ORDER BY T.[Name];
