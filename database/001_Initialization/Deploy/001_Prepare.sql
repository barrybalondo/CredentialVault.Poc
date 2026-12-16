-- Do not roll back an existing transaction on error.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Run this file alone in an autocommit session.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Required session settings for the filtered history index.
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET QUOTED_IDENTIFIER ON;

-- Leave NULL for a new installation. To adopt a pre-numbered vault only,
-- supply its exact database name in a private copy. Back it up first.
DECLARE @AdoptDatabase SYSNAME = NULL;

SELECT SERVERPROPERTY('ServerName') AS [ServerName], SERVERPROPERTY('ProductVersion') AS [ProductVersion],
    DB_NAME() AS [DatabaseName];

IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
    OR DATABASEPROPERTYEX(DB_NAME(), 'Updateability') <> 'READ_WRITE'
    OR (@AdoptDatabase IS NOT NULL AND @AdoptDatabase <> DB_NAME())
BEGIN
    THROW 51000, 'Select the intended writable application database.', 1;
END;

BEGIN TRANSACTION;

-- The first session needs a database lock before the history table exists.
DECLARE @LockResult INT;

EXEC @LockResult = sys.sp_getapplock
    @Resource = N'CredentialVault.Prepare',
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = 15000;

IF @LockResult < 0
BEGIN
    THROW 51104, 'Could not lock deployment setup. Retry later.', 1;
END;

IF OBJECT_ID(N'dbo.VaultDeploymentHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.VaultDeploymentHistory (
        [VaultDeploymentHistoryId] BIGINT IDENTITY(1, 1) NOT NULL PRIMARY KEY,
        [DeploymentNumber] INT NOT NULL,
        [StepNumber] INT NOT NULL,
        [ScriptName] NVARCHAR(128) NOT NULL,
        [IsAdopted] BIT NOT NULL DEFAULT 0,
        [AppliedAt] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        [AppliedBy] SYSNAME NOT NULL DEFAULT ORIGINAL_LOGIN(),
        [DataHash] BINARY(32) NULL,
        [RolledBackAt] DATETIME2 NULL,
        [RolledBackBy] SYSNAME NULL,
        [RollbackScript] NVARCHAR(128) NULL
    );

    CREATE UNIQUE INDEX IX_VaultDeploymentHistory_Active
        ON dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber])
        WHERE [RolledBackAt] IS NULL;
END;

IF EXISTS (SELECT 1 FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK) WHERE [RolledBackAt] IS NULL)
BEGIN
    SELECT [DeploymentNumber], [StepNumber], [ScriptName], [IsAdopted], [AppliedAt]
    FROM dbo.VaultDeploymentHistory
    WHERE [RolledBackAt] IS NULL
    ORDER BY [DeploymentNumber], [StepNumber];

    COMMIT TRANSACTION;
    RETURN;
END;

IF @AdoptDatabase IS NULL
BEGIN
    IF EXISTS (
        SELECT 1 FROM sys.tables
        WHERE [is_ms_shipped] = 0 AND [object_id] <> OBJECT_ID(N'dbo.VaultDeploymentHistory')
    )
        OR DATABASE_PRINCIPAL_ID(N'VaultRuntime') IS NOT NULL
        OR OBJECT_ID(N'dbo.PurgeExpiredAudit') IS NOT NULL
    BEGIN
        THROW 51001, 'Fresh installation requires an empty database. Check the adoption instructions.', 1;
    END;

    INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
    VALUES (1, 1, N'001_Prepare.sql');

    COMMIT TRANSACTION;
    PRINT 'Prepared empty database. Continue with 001 step 002.';
    RETURN;
END;

-- Adoption is a baseline marker, never permission to undo pre-existing objects.
-- Verify the common catalog shared by the EF and manual installations.
IF EXISTS (
    SELECT 1
    FROM (
        VALUES
            (N'AspNetRoles', N'Id,Name,NormalizedName,ConcurrencyStamp'),
            (N'AspNetUsers',
                N'Id,DisplayName,IsDisabled,InvitedDate,DeletedDate,PasswordChanged,LastSignIn,'
                + N'PendingEmail,UserName,NormalizedUserName,Email,NormalizedEmail,EmailConfirmed,'
                + N'PasswordHash,SecurityStamp,ConcurrencyStamp,PhoneNumber,PhoneNumberConfirmed,'
                + N'TwoFactorEnabled,LockoutEnd,LockoutEnabled,AccessFailedCount'),
            (N'AuditEvent',
                N'Id,EventDate,ActorUserId,ActorName,ActorEmail,ActorRole,Category,EventType,Succeeded,'
                + N'FailureReason,TargetType,TargetId,TargetName,VaultId,Personal,Details,IpAddress,'
                + N'UserAgent'),
            (N'AspNetRoleClaims', N'Id,RoleId,ClaimType,ClaimValue'),
            (N'AspNetUserClaims', N'Id,UserId,ClaimType,ClaimValue'),
            (N'AspNetUserLogins', N'LoginProvider,ProviderKey,ProviderDisplayName,UserId'),
            (N'AspNetUserRoles', N'UserId,RoleId'),
            (N'AspNetUserTokens', N'UserId,LoginProvider,Name,Value'),
            (N'Vault', N'Id,Name,Description,OwnerUserId,CreatedDate,CreatedByUserId,DeletedDate'),
            (N'Credential',
                N'Id,VaultId,Type,Name,Username,Url,Host,DatabaseName,TenantId,SecretEncrypted,'
                + N'Environment,Owner,Notes,ExpiresDate,LastRotatedDate,CreatedDate,CreatedByUserId,'
                + N'ModifiedDate,ModifiedByUserId,DeletedDate,DeletedByUserId'),
            (N'VaultMember', N'VaultId,UserId,Role,AddedByUserId,AddedDate')
    ) AS T ([TableName], [ColumnNames])
    WHERE NOT EXISTS (
        SELECT 1 FROM sys.indexes AS I
        WHERE I.[object_id] = OBJECT_ID(N'dbo.' + T.[TableName], N'U')
            AND I.[is_primary_key] = 1 AND I.[is_disabled] = 0
    )
        OR EXISTS (
            SELECT 1 FROM STRING_SPLIT(T.[ColumnNames], ',') AS C
            WHERE COL_LENGTH(N'dbo.' + T.[TableName], C.[value]) IS NULL
        )
)
    OR COL_LENGTH(N'dbo.Credential', N'Environment') <> 40
    OR COL_LENGTH(N'dbo.Credential', N'SecretEncrypted') <> -1
    OR OBJECT_ID(N'dbo.PurgeExpiredAudit', N'P') IS NULL
    OR NOT EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE [parent_object_id] = OBJECT_ID(N'dbo.VaultMember') AND [name] = N'CK_MemberRole'
            AND [is_disabled] = 0 AND [is_not_trusted] = 0
    )
    OR NOT EXISTS (
        SELECT 1 FROM sys.database_principals
        WHERE [name] = N'VaultRuntime' AND [type] = 'R'
    )
BEGIN
    THROW 51105, 'Unrecognized vault tables, procedure or role. No baseline was recorded.', 1;
END;

IF EXISTS (
    SELECT 1
    FROM (VALUES
        (N'FK_AspNetRoleClaims_AspNetRoles_RoleId'),
        (N'FK_AspNetUserClaims_AspNetUsers_UserId'),
        (N'FK_AspNetUserLogins_AspNetUsers_UserId'),
        (N'FK_AspNetUserRoles_AspNetRoles_RoleId'),
        (N'FK_AspNetUserRoles_AspNetUsers_UserId'),
        (N'FK_AspNetUserTokens_AspNetUsers_UserId'),
        (N'FK_Vault_AspNetUsers_OwnerUserId'),
        (N'FK_Credential_Vault_VaultId'),
        (N'FK_VaultMember_AspNetUsers_UserId'),
        (N'FK_VaultMember_Vault_VaultId')
    ) AS K ([KeyName])
    WHERE NOT EXISTS (
        SELECT 1 FROM sys.foreign_keys AS FK
        WHERE FK.[object_id] = OBJECT_ID(N'dbo.' + K.[KeyName])
            AND FK.[is_disabled] = 0 AND FK.[is_not_trusted] = 0
    )
)
    OR EXISTS (
        SELECT 1
        FROM (VALUES
            (N'AspNetRoleClaims', N'IX_AspNetRoleClaims_RoleId', 0),
            (N'AspNetRoles', N'RoleNameIndex', 1),
            (N'AspNetUserClaims', N'IX_AspNetUserClaims_UserId', 0),
            (N'AspNetUserLogins', N'IX_AspNetUserLogins_UserId', 0),
            (N'AspNetUserRoles', N'IX_AspNetUserRoles_RoleId', 0),
            (N'AspNetUsers', N'EmailIndex', 1),
            (N'AspNetUsers', N'UserNameIndex', 1),
            (N'AuditEvent', N'IX_AuditEvent_ActorUserId_EventDate', 0),
            (N'AuditEvent', N'IX_AuditEvent_EventDate', 0),
            (N'AuditEvent', N'IX_AuditEvent_TargetId_EventDate', 0),
            (N'AuditEvent', N'IX_AuditEvent_VaultId_EventDate', 0),
            (N'Credential', N'IX_Credential_VaultId_DeletedDate_Name', 0),
            (N'Vault', N'IX_Vault_OwnerUserId', 1),
            (N'VaultMember', N'IX_VaultMember_UserId', 0)
        ) AS E ([TableName], [IndexName], [IsUnique])
        WHERE NOT EXISTS (
            SELECT 1 FROM sys.indexes AS I
            WHERE I.[object_id] = OBJECT_ID(N'dbo.' + E.[TableName]) AND I.[name] = E.[IndexName]
                AND I.[is_disabled] = 0 AND I.[is_unique] = E.[IsUnique]
        )
    )
BEGIN
    THROW 51106, 'Incomplete base constraints or indexes. Inspect the existing database.', 1;
END;

DECLARE @HasLookup BIT = CASE WHEN OBJECT_ID(N'dbo.CredentialEnvironment', N'U') IS NULL THEN 0 ELSE 1 END;

-- Compare all expected application grants, including the read-only lookup when present.
IF EXISTS (
    SELECT 1
    FROM (VALUES
        (N'AspNetUsers'),
        (N'AspNetRoles'),
        (N'AspNetUserRoles'),
        (N'AspNetUserClaims'),
        (N'AspNetRoleClaims'),
        (N'AspNetUserLogins'),
        (N'AspNetUserTokens'),
        (N'Vault'),
        (N'VaultMember'),
        (N'Credential')
    ) AS T ([TableName])
    CROSS JOIN (VALUES ('SELECT'), ('INSERT'), ('UPDATE'), ('DELETE')) AS P ([PermissionName])
    WHERE NOT EXISTS (
        SELECT 1 FROM sys.database_permissions AS DP
        WHERE DP.[grantee_principal_id] = DATABASE_PRINCIPAL_ID(N'VaultRuntime')
            AND DP.[class] = 1 AND DP.[major_id] = OBJECT_ID(N'dbo.' + T.[TableName])
            AND DP.[minor_id] = 0 AND DP.[state] = 'G' AND DP.[permission_name] = P.[PermissionName]
    )
)
    OR EXISTS (
        SELECT 1
        FROM (VALUES
            (N'AuditEvent', 'SELECT'), (N'AuditEvent', 'INSERT'),
            (N'PurgeExpiredAudit', 'EXECUTE'), (N'CredentialEnvironment', 'SELECT')
        ) AS E ([ObjectName], [PermissionName])
        WHERE (E.[ObjectName] <> N'CredentialEnvironment' OR @HasLookup = 1)
            AND NOT EXISTS (
                SELECT 1 FROM sys.database_permissions AS DP
                WHERE DP.[grantee_principal_id] = DATABASE_PRINCIPAL_ID(N'VaultRuntime')
                    AND DP.[class] = 1 AND DP.[major_id] = OBJECT_ID(N'dbo.' + E.[ObjectName])
                    AND DP.[minor_id] = 0 AND DP.[state] = 'G' AND DP.[permission_name] = E.[PermissionName]
            )
    )
    OR EXISTS (
        SELECT 1 FROM sys.database_permissions
        WHERE [grantee_principal_id] = DATABASE_PRINCIPAL_ID(N'VaultRuntime')
            AND [state] IN ('G', 'W')
            AND (([major_id] = OBJECT_ID(N'dbo.AuditEvent') AND [permission_name] NOT IN ('SELECT', 'INSERT'))
                OR ([major_id] = OBJECT_ID(N'dbo.CredentialEnvironment') AND [permission_name] <> 'SELECT'))
    )
BEGIN
    THROW 51107, 'Unexpected VaultRuntime permission contract. Review grants before adoption.', 1;
END;

IF @HasLookup = 0
BEGIN
    IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
        OR EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE [object_id] = OBJECT_ID(N'dbo.Credential') AND [name] = N'IX_Credential_Environment'
        )
    BEGIN
        THROW 51108, 'Expected the original EF database before the lookup upgrade.', 1;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE [MigrationId] = N'20261215010729_InitialVault')
    BEGIN
        THROW 51108, 'The original EF migration was not found.', 1;
    END;
END
ELSE
BEGIN
    IF ISNULL(COL_LENGTH(N'dbo.CredentialEnvironment', N'Name'), 0) <> 40
        OR ISNULL(COL_LENGTH(N'dbo.CredentialEnvironment', N'BadgeColor'), 0) <> 9
        OR (
            SELECT COUNT(*) FROM sys.check_constraints
            WHERE [parent_object_id] = OBJECT_ID(N'dbo.CredentialEnvironment')
                AND [name] IN (N'CK_CredentialEnvironment_Name', N'CK_CredentialEnvironment_BadgeColor')
                AND [is_disabled] = 0 AND [is_not_trusted] = 0
        ) <> 2
        OR NOT EXISTS (
            SELECT 1 FROM sys.default_constraints
            WHERE [parent_object_id] = OBJECT_ID(N'dbo.CredentialEnvironment')
                AND COL_NAME([parent_object_id], [parent_column_id]) = N'BadgeColor'
                AND [definition] = N'(''secondary'')'
        )
        OR NOT EXISTS (
            SELECT 1 FROM sys.foreign_keys
            WHERE [object_id] = OBJECT_ID(N'dbo.FK_Credential_CredentialEnvironment_Environment')
                AND [parent_object_id] = OBJECT_ID(N'dbo.Credential')
                AND [referenced_object_id] = OBJECT_ID(N'dbo.CredentialEnvironment')
                AND [is_disabled] = 0 AND [is_not_trusted] = 0
        )
        OR NOT EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE [object_id] = OBJECT_ID(N'dbo.Credential') AND [name] = N'IX_Credential_Environment'
                AND [is_disabled] = 0
        )
    BEGIN
        THROW 51109, 'Incomplete environment lookup. Inspect the previous upgrade.', 1;
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.CredentialEnvironment WHERE [Name] = N'Prod')
    BEGIN
        THROW 51109, 'Missing Prod. Review the existing environment data.', 1;
    END;
END;

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName], [IsAdopted])
VALUES (1, 6, N'001_Prepare.sql', 1);

IF @HasLookup = 1
BEGIN
    INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName], [IsAdopted])
    VALUES (2, 3, N'001_Prepare.sql', 1);

    PRINT 'Adopted 001 and 002. No deployment steps remain.';
END
ELSE
BEGIN
    PRINT 'Adopted 001. Continue with deployment 002.';
END;

COMMIT TRANSACTION;
