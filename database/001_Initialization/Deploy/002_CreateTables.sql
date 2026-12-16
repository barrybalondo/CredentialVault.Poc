-- Do not roll back an existing transaction on error.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Run this file alone in an autocommit session.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.VaultDeploymentHistory', N'U') IS NULL
BEGIN
    THROW 51110, 'Select the intended database and run 001_Prepare.sql first.', 1;
END;

SET ANSI_PADDING ON;
BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 1 OR @Step <> 1
BEGIN
    THROW 51101, 'Expected deployment 001 through step 001. Check active history and run only the next step.', 1;
END;

IF EXISTS (
    SELECT 1 FROM sys.tables
    WHERE [is_ms_shipped] = 0 AND [object_id] <> OBJECT_ID(N'dbo.VaultDeploymentHistory')
)
BEGIN
    THROW 51102, 'Initialization requires an empty application database.', 1;
END;

CREATE TABLE dbo.AspNetRoles (
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Name] NVARCHAR(256) NULL,
    [NormalizedName] NVARCHAR(256) NULL,
    [ConcurrencyStamp] NVARCHAR(MAX) NULL,
    CONSTRAINT PK_AspNetRoles PRIMARY KEY ([Id])
);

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

CREATE TABLE dbo.AspNetRoleClaims (
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [RoleId] UNIQUEIDENTIFIER NOT NULL,
    [ClaimType] NVARCHAR(MAX) NULL,
    [ClaimValue] NVARCHAR(MAX) NULL,
    CONSTRAINT PK_AspNetRoleClaims PRIMARY KEY ([Id]),
    CONSTRAINT FK_AspNetRoleClaims_AspNetRoles_RoleId
        FOREIGN KEY ([RoleId]) REFERENCES dbo.AspNetRoles ([Id]) ON DELETE CASCADE
);

CREATE TABLE dbo.AspNetUserClaims (
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    [ClaimType] NVARCHAR(MAX) NULL,
    [ClaimValue] NVARCHAR(MAX) NULL,
    CONSTRAINT PK_AspNetUserClaims PRIMARY KEY ([Id]),
    CONSTRAINT FK_AspNetUserClaims_AspNetUsers_UserId
        FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
);

CREATE TABLE dbo.AspNetUserLogins (
    [LoginProvider] NVARCHAR(450) NOT NULL,
    [ProviderKey] NVARCHAR(450) NOT NULL,
    [ProviderDisplayName] NVARCHAR(MAX) NULL,
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_AspNetUserLogins PRIMARY KEY ([LoginProvider], [ProviderKey]),
    CONSTRAINT FK_AspNetUserLogins_AspNetUsers_UserId
        FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
);

CREATE TABLE dbo.AspNetUserRoles (
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    [RoleId] UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_AspNetUserRoles PRIMARY KEY ([UserId], [RoleId]),
    CONSTRAINT FK_AspNetUserRoles_AspNetRoles_RoleId
        FOREIGN KEY ([RoleId]) REFERENCES dbo.AspNetRoles ([Id]) ON DELETE CASCADE,
    CONSTRAINT FK_AspNetUserRoles_AspNetUsers_UserId
        FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
);

CREATE TABLE dbo.AspNetUserTokens (
    [UserId] UNIQUEIDENTIFIER NOT NULL,
    [LoginProvider] NVARCHAR(450) NOT NULL,
    [Name] NVARCHAR(450) NOT NULL,
    [Value] NVARCHAR(MAX) NULL,
    CONSTRAINT PK_AspNetUserTokens PRIMARY KEY ([UserId], [LoginProvider], [Name]),
    CONSTRAINT FK_AspNetUserTokens_AspNetUsers_UserId
        FOREIGN KEY ([UserId]) REFERENCES dbo.AspNetUsers ([Id]) ON DELETE CASCADE
);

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

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (1, 2, N'002_CreateTables.sql');

COMMIT TRANSACTION;
