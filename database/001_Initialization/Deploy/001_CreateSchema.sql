-- Fresh installation only. Select an empty, dedicated database.

-- Require autocommit so the script can safely manage its own transaction.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Use a new SSMS window with autocommit enabled.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- SQL Server requires these settings to create filtered indexes.
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET QUOTED_IDENTIFIER ON;

-- Prevent changes to system or read-only databases.
IF DB_ID() <= 4 OR DATABASEPROPERTYEX(DB_NAME(), 'Updateability') <> 'READ_WRITE'
BEGIN
    THROW 51000, 'Select the writable application database in SSMS.', 1;
END;

-- Reject existing tables or a partial vault installation.
IF EXISTS (SELECT 1 FROM sys.tables WHERE [is_ms_shipped] = 0)
    OR DATABASE_PRINCIPAL_ID(N'VaultRuntime') IS NOT NULL
    OR OBJECT_ID(N'dbo.PurgeExpiredAudit') IS NOT NULL
BEGIN
    THROW 51001, 'Initialization requires an empty database. Check the selected target.', 1;
END;

BEGIN TRY
    BEGIN TRANSACTION;

    -- ASP.NET Core Identity roles for application access, including Admin.
    CREATE TABLE dbo.AspNetRoles (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [Name] NVARCHAR(256) NULL,
        [NormalizedName] NVARCHAR(256) NULL,
        [ConcurrencyStamp] NVARCHAR(MAX) NULL,
        CONSTRAINT PK_AspNetRoles PRIMARY KEY ([Id])
    );

    -- Local sign-in accounts, password hashes, invitation status and lockout settings.
    CREATE TABLE dbo.AspNetUsers (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [DisplayName] NVARCHAR(256) NOT NULL,
        [IsDisabled] BIT NOT NULL,
        [InvitedDate] DATETIME2 NULL,
        [DeletedDate] DATETIME2 NULL,
        [PasswordChanged] DATETIME2 NULL,
        [LastSignIn] DATETIME2 NULL,
        [PendingEmail] NVARCHAR(256) NULL,
        [UserName] NVARCHAR(256) NULL,
        [NormalizedUserName] NVARCHAR(256) NULL,
        [Email] NVARCHAR(256) NULL,
        [NormalizedEmail] NVARCHAR(256) NULL,
        [EmailConfirmed] BIT NOT NULL,
        [PasswordHash] NVARCHAR(MAX) NULL,
        [SecurityStamp] NVARCHAR(MAX) NULL,
        [ConcurrencyStamp] NVARCHAR(MAX) NULL,
        [PhoneNumber] NVARCHAR(MAX) NULL,
        [PhoneNumberConfirmed] BIT NOT NULL,
        [TwoFactorEnabled] BIT NOT NULL,
        [LockoutEnd] DATETIMEOFFSET NULL,
        [LockoutEnabled] BIT NOT NULL,
        [AccessFailedCount] INT NOT NULL,
        CONSTRAINT PK_AspNetUsers PRIMARY KEY ([Id])
    );

    -- Assigns application roles to users. Team roles live in VaultMember.
    CREATE TABLE dbo.AspNetUserRoles (
        [UserId] UNIQUEIDENTIFIER NOT NULL,
        [RoleId] UNIQUEIDENTIFIER NOT NULL,
        CONSTRAINT PK_AspNetUserRoles PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT FK_AspNetUserRoles_AspNetRoles_RoleId
            FOREIGN KEY ([RoleId]) REFERENCES dbo.AspNetRoles ([Id]) ON DELETE CASCADE,
        CONSTRAINT FK_AspNetUserRoles_AspNetUsers_UserId
            FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
    );

    -- Identity claims attached to a role.
    CREATE TABLE dbo.AspNetRoleClaims (
        [Id] INT IDENTITY(1, 1) NOT NULL,
        [RoleId] UNIQUEIDENTIFIER NOT NULL,
        [ClaimType] NVARCHAR(MAX) NULL,
        [ClaimValue] NVARCHAR(MAX) NULL,
        CONSTRAINT PK_AspNetRoleClaims PRIMARY KEY ([Id]),
        CONSTRAINT FK_AspNetRoleClaims_AspNetRoles_RoleId
            FOREIGN KEY ([RoleId]) REFERENCES dbo.AspNetRoles ([Id]) ON DELETE CASCADE
    );

    -- Identity claims attached directly to a user.
    CREATE TABLE dbo.AspNetUserClaims (
        [Id] INT IDENTITY(1, 1) NOT NULL,
        [UserId] UNIQUEIDENTIFIER NOT NULL,
        [ClaimType] NVARCHAR(MAX) NULL,
        [ClaimValue] NVARCHAR(MAX) NULL,
        CONSTRAINT PK_AspNetUserClaims PRIMARY KEY ([Id]),
        CONSTRAINT FK_AspNetUserClaims_AspNetUsers_UserId
            FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
    );

    -- The 128-character limit keeps login and token keys within SQL Server's index size limit.
    -- Identity uses this table only for external sign-ins.
    CREATE TABLE dbo.AspNetUserLogins (
        [LoginProvider] NVARCHAR(128) NOT NULL,
        [ProviderKey] NVARCHAR(128) NOT NULL,
        [ProviderDisplayName] NVARCHAR(MAX) NULL,
        [UserId] UNIQUEIDENTIFIER NOT NULL,
        CONSTRAINT PK_AspNetUserLogins PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT FK_AspNetUserLogins_AspNetUsers_UserId
            FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
    );

    -- Identity tokens used for actions such as verifying an email change.
    CREATE TABLE dbo.AspNetUserTokens (
        [UserId] UNIQUEIDENTIFIER NOT NULL,
        [LoginProvider] NVARCHAR(128) NOT NULL,
        [Name] NVARCHAR(128) NOT NULL,
        [Value] NVARCHAR(MAX) NULL,
        CONSTRAINT PK_AspNetUserTokens PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT FK_AspNetUserTokens_AspNetUsers_UserId
            FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
    );

    -- Personal vaults have an owner. Team vaults use the membership table.
    CREATE TABLE dbo.Vault (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [Name] NVARCHAR(200) NOT NULL,
        [Description] NVARCHAR(500) NULL,
        [OwnerUserId] UNIQUEIDENTIFIER NULL,
        [CreatedDate] DATETIME2 NOT NULL,
        [CreatedByUserId] UNIQUEIDENTIFIER NOT NULL,
        [DeletedDate] DATETIME2 NULL,
        CONSTRAINT PK_Vault PRIMARY KEY ([Id]),
        CONSTRAINT FK_Vault_AspNetUsers_OwnerUserId
            FOREIGN KEY ([OwnerUserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE NO ACTION
    );

    -- Assigns one team role per user and vault.
    CREATE TABLE dbo.VaultMember (
        [VaultId] UNIQUEIDENTIFIER NOT NULL,
        [UserId] UNIQUEIDENTIFIER NOT NULL,
        [Role] NVARCHAR(20) NOT NULL,
        [AddedByUserId] UNIQUEIDENTIFIER NOT NULL,
        [AddedDate] DATETIME2 NOT NULL,
        CONSTRAINT PK_VaultMember PRIMARY KEY ([VaultId], [UserId]),
        CONSTRAINT CK_MemberRole CHECK ([Role] IN ('Owner', 'Editor', 'Viewer')),
        CONSTRAINT FK_VaultMember_AspNetUsers_UserId
            FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE NO ACTION,
        CONSTRAINT FK_VaultMember_Vault_VaultId
            FOREIGN KEY ([VaultId]) REFERENCES dbo.Vault ([Id]) ON DELETE CASCADE
    );

    -- Searchable metadata and application-encrypted secrets. DeletedDate supports recovery.
    CREATE TABLE dbo.Credential (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [VaultId] UNIQUEIDENTIFIER NOT NULL,
        [Type] NVARCHAR(20) NOT NULL,
        [Name] NVARCHAR(200) NOT NULL,
        [Username] NVARCHAR(256) NULL,
        [Url] NVARCHAR(500) NULL,
        [Host] NVARCHAR(255) NULL,
        [DatabaseName] NVARCHAR(128) NULL,
        [TenantId] NVARCHAR(64) NULL,
        [SecretEncrypted] NVARCHAR(MAX) NOT NULL,
        [Environment] NVARCHAR(20) NOT NULL,
        [Owner] NVARCHAR(200) NULL,
        [Notes] NVARCHAR(MAX) NULL,
        [ExpiresDate] DATE NULL,
        [LastRotatedDate] DATETIME2 NULL,
        [CreatedDate] DATETIME2 NOT NULL,
        [CreatedByUserId] UNIQUEIDENTIFIER NOT NULL,
        [ModifiedDate] DATETIME2 NULL,
        [ModifiedByUserId] UNIQUEIDENTIFIER NULL,
        [DeletedDate] DATETIME2 NULL,
        [DeletedByUserId] UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Credential PRIMARY KEY ([Id]),
        CONSTRAINT FK_Credential_Vault_VaultId
            FOREIGN KEY ([VaultId]) REFERENCES dbo.Vault ([Id]) ON DELETE NO ACTION
    );

    -- Activity snapshots survive changes to the original user or credential.
    CREATE TABLE dbo.AuditEvent (
        [Id] UNIQUEIDENTIFIER NOT NULL,
        [EventDate] DATETIME2 NOT NULL,
        [ActorUserId] UNIQUEIDENTIFIER NULL,
        [ActorName] NVARCHAR(256) NOT NULL,
        [ActorEmail] NVARCHAR(256) NOT NULL,
        [ActorRole] NVARCHAR(20) NOT NULL,
        [Category] NVARCHAR(20) NOT NULL,
        [EventType] NVARCHAR(100) NOT NULL,
        [Succeeded] BIT NOT NULL,
        [FailureReason] NVARCHAR(200) NULL,
        [TargetType] NVARCHAR(20) NULL,
        [TargetId] UNIQUEIDENTIFIER NULL,
        [TargetName] NVARCHAR(256) NULL,
        [VaultId] UNIQUEIDENTIFIER NULL,
        [Personal] BIT NOT NULL,
        [Details] NVARCHAR(MAX) NULL,
        [IpAddress] NVARCHAR(45) NOT NULL,
        [UserAgent] NVARCHAR(400) NOT NULL,
        CONSTRAINT PK_AuditEvent PRIMARY KEY ([Id])
    );

    -- Keep role names, usernames and email addresses unique when provided.
    CREATE INDEX IX_AspNetRoleClaims_RoleId ON dbo.AspNetRoleClaims ([RoleId]);
    CREATE UNIQUE INDEX RoleNameIndex ON dbo.AspNetRoles ([NormalizedName])
    WHERE [NormalizedName] IS NOT NULL;
    CREATE INDEX IX_AspNetUserClaims_UserId ON dbo.AspNetUserClaims ([UserId]);
    CREATE INDEX IX_AspNetUserLogins_UserId ON dbo.AspNetUserLogins ([UserId]);
    CREATE INDEX IX_AspNetUserRoles_RoleId ON dbo.AspNetUserRoles ([RoleId]);
    CREATE UNIQUE INDEX EmailIndex ON dbo.AspNetUsers ([NormalizedEmail])
    WHERE [NormalizedEmail] IS NOT NULL;
    CREATE UNIQUE INDEX UserNameIndex ON dbo.AspNetUsers ([NormalizedUserName])
    WHERE [NormalizedUserName] IS NOT NULL;

    -- Support audit filtering and the retention job.
    CREATE INDEX IX_AuditEvent_ActorUserId_EventDate ON dbo.AuditEvent ([ActorUserId], [EventDate]);
    CREATE INDEX IX_AuditEvent_EventDate ON dbo.AuditEvent ([EventDate]);
    CREATE INDEX IX_AuditEvent_TargetId_EventDate ON dbo.AuditEvent ([TargetId], [EventDate]);
    CREATE INDEX IX_AuditEvent_VaultId_EventDate ON dbo.AuditEvent ([VaultId], [EventDate]);

    -- Support vault listings and enforce one personal vault per owner.
    CREATE INDEX IX_Credential_VaultId_DeletedDate_Name ON dbo.Credential ([VaultId], [DeletedDate], [Name]);
    CREATE UNIQUE INDEX IX_Vault_OwnerUserId ON dbo.Vault ([OwnerUserId])
    WHERE [OwnerUserId] IS NOT NULL;
    CREATE INDEX IX_VaultMember_UserId ON dbo.VaultMember ([UserId]);

    -- The app can only delete audit events older than one year.
    EXEC sys.sp_executesql N'CREATE PROCEDURE dbo.PurgeExpiredAudit
    AS
    BEGIN
        SET NOCOUNT ON;

        DELETE FROM dbo.AuditEvent
        WHERE [EventDate] < DATEADD(YEAR, -1, SYSUTCDATETIME());
    END;';

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;
