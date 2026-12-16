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

-- In a private SSMS window replace both NULL values with N'address@example.test'
-- literals for two different administrators. Do not save deployment values here.
DECLARE @AdminEmail1 NVARCHAR(MAX) = NULL;
DECLARE @AdminEmail2 NVARCHAR(MAX) = NULL;

-- Validate before narrowing to the Identity email length. The sign-in name is
-- the email, so the local part must also use Identity's allowed characters.
IF EXISTS (
    SELECT 1
    FROM (VALUES (@AdminEmail1), (@AdminEmail2)) AS A ([Email])
    WHERE A.[Email] IS NULL
        OR DATALENGTH(A.[Email]) > 512
        OR A.[Email] NOT LIKE N'_%@_%._%'
        OR A.[Email] LIKE N'%@%@%'
        OR A.[Email] LIKE N'%..%'
        OR A.[Email] LIKE N'.%'
        OR A.[Email] LIKE N'%.@%'
        OR A.[Email] COLLATE Latin1_General_100_BIN2 LIKE N'%[^A-Za-z0-9._+@-]%'
        OR SUBSTRING(A.[Email], CHARINDEX(N'@', A.[Email]) + 1, 256)
            COLLATE Latin1_General_100_BIN2 LIKE N'%[^A-Za-z0-9.-]%'
        OR A.[Email] LIKE N'%@[-.]%'
        OR A.[Email] LIKE N'%[-.]'
        OR A.[Email] LIKE N'%.-%'
        OR A.[Email] LIKE N'%-.%'
)
BEGIN
    THROW 51003, 'Supply two valid administrator email addresses.', 1;
END;

DECLARE @Admins TABLE (
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Email] NVARCHAR(256) NOT NULL,
    [NormalizedEmail] NVARCHAR(256) NOT NULL
);

INSERT INTO @Admins ([Id], [Email], [NormalizedEmail])
SELECT
    NEWID(),
    A.[Email],
    UPPER(A.[Email] COLLATE Latin1_General_100_CI_AS)
FROM (VALUES (@AdminEmail1), (@AdminEmail2)) AS A ([Email]);

IF (SELECT COUNT(DISTINCT [NormalizedEmail]) FROM @Admins) <> 2
BEGIN
    THROW 51004, 'The administrator addresses must be distinct.', 1;
END;

BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

-- Only a matching seed can be replayed. Never promote or reset an existing user.
IF @Deployment > 1 OR (@Deployment = 1 AND @Step >= 5)
BEGIN
    IF (
        SELECT COUNT(*)
        FROM @Admins AS A
        INNER JOIN dbo.AspNetUsers AS U ON U.[NormalizedEmail] = A.[NormalizedEmail]
            AND U.[NormalizedUserName] = A.[NormalizedEmail]
        INNER JOIN dbo.AspNetUserRoles AS UR ON UR.[UserId] = U.[Id]
        INNER JOIN dbo.AspNetRoles AS R ON R.[Id] = UR.[RoleId]
        INNER JOIN dbo.Vault AS V ON V.[OwnerUserId] = U.[Id]
        WHERE R.[NormalizedName] = N'ADMIN'
    ) <> 2
    BEGIN
        THROW 51005, 'Existing accounts conflict with the seed. Manage existing users in the application.', 1;
    END;

    COMMIT TRANSACTION;
    RETURN;
END;

IF @Deployment <> 1 OR @Step <> 4
BEGIN
    THROW 51101, 'Expected deployment 001 through step 004. Check active history and run only the next step.', 1;
END;

IF EXISTS (SELECT 1 FROM dbo.AspNetUsers WITH (TABLOCKX, HOLDLOCK))
    OR EXISTS (SELECT 1 FROM dbo.AspNetRoles WITH (TABLOCKX, HOLDLOCK))
    OR EXISTS (SELECT 1 FROM dbo.Vault WITH (TABLOCKX, HOLDLOCK))
BEGIN
    THROW 51005, 'Initial accounts require empty user, role and vault tables.', 1;
END;

DECLARE @AdminRoleId UNIQUEIDENTIFIER = NEWID();

INSERT INTO dbo.AspNetRoles ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
VALUES (@AdminRoleId, N'Admin', N'ADMIN', CONVERT(NVARCHAR(36), NEWID()));

-- A null InvitedDate indicates that the application still needs to send the first invitation.
INSERT INTO dbo.AspNetUsers (
    [Id],
    [DisplayName],
    [IsDisabled],
    [InvitedDate],
    [UserName],
    [NormalizedUserName],
    [Email],
    [NormalizedEmail],
    [EmailConfirmed],
    [PasswordHash],
    [SecurityStamp],
    [ConcurrencyStamp],
    [PhoneNumberConfirmed],
    [TwoFactorEnabled],
    [LockoutEnabled],
    [AccessFailedCount]
)
SELECT
    A.[Id],
    LEFT(A.[Email], CHARINDEX(N'@', A.[Email]) - 1),
    0,
    NULL,
    A.[Email],
    A.[NormalizedEmail],
    A.[Email],
    A.[NormalizedEmail],
    0,
    NULL,
    CONVERT(NVARCHAR(36), NEWID()),
    CONVERT(NVARCHAR(36), NEWID()),
    0,
    1,
    1,
    0
FROM @Admins AS A;

INSERT INTO dbo.AspNetUserRoles ([UserId], [RoleId])
SELECT A.[Id], @AdminRoleId
FROM @Admins AS A;

INSERT INTO dbo.Vault ([Id], [Name], [OwnerUserId], [CreatedDate], [CreatedByUserId])
SELECT NEWID(), N'My vault', A.[Id], SYSUTCDATETIME(), A.[Id]
FROM @Admins AS A;

DECLARE @DataHash BINARY(32) = HASHBYTES('SHA2_256',
    (
        SELECT
            [Id], [Name], [NormalizedName], [ConcurrencyStamp]
        FROM dbo.AspNetRoles WITH (TABLOCKX, HOLDLOCK)
        ORDER BY [Id]
        FOR JSON PATH
    )
    + (
        SELECT
            [Id], [DisplayName], [IsDisabled], [InvitedDate], [DeletedDate], [PasswordChanged], [LastSignIn],
            [PendingEmail], [UserName], [NormalizedUserName], [Email], [NormalizedEmail], [EmailConfirmed],
            [PasswordHash], [SecurityStamp], [ConcurrencyStamp], [PhoneNumber], [PhoneNumberConfirmed],
            [TwoFactorEnabled], [LockoutEnd], [LockoutEnabled], [AccessFailedCount]
        FROM dbo.AspNetUsers WITH (TABLOCKX, HOLDLOCK)
        ORDER BY [Id]
        FOR JSON PATH
    )
    + (
        SELECT
            [UserId], [RoleId]
        FROM dbo.AspNetUserRoles WITH (TABLOCKX, HOLDLOCK)
        ORDER BY [UserId], [RoleId]
        FOR JSON PATH
    )
    + (
        SELECT
            [Id], [Name], [Description], [OwnerUserId], [CreatedDate], [CreatedByUserId], [DeletedDate]
        FROM dbo.Vault WITH (TABLOCKX, HOLDLOCK)
        ORDER BY [Id]
        FOR JSON PATH
    ));

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName], [DataHash])
VALUES (1, 5, N'005_InsertInitialUsers.sql', @DataHash);

COMMIT TRANSACTION;
