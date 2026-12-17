-- Fresh installation only. Create two pending Admin accounts and their personal vaults.

-- Edit only in a private SSMS window. Use the format N'address@example.test'.
DECLARE @AdminEmail1 NVARCHAR(MAX) = NULL; -- Replace NULL with the first admin's email.
DECLARE @AdminEmail2 NVARCHAR(MAX) = NULL; -- Replace NULL with a different admin's email.

-- Require autocommit so the script can safely manage its own transaction.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
    RAISERROR('Use a new SSMS window with autocommit enabled.', 16, 1);
    RETURN;
END;

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Prevent changes to system or read-only databases.
IF DB_ID() <= 4 OR DATABASEPROPERTYEX(DB_NAME(), 'Updateability') <> 'READ_WRITE'
BEGIN
    THROW 51000, 'Select the writable application database in SSMS.', 1;
END;

IF DATABASE_PRINCIPAL_ID(N'VaultRuntime') IS NULL
BEGIN
    THROW 51002, 'Run 002_ConfigurePermissions.sql first.', 1;
END;

-- Check that both email addresses can be used for sign-in.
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

BEGIN TRY
    BEGIN TRANSACTION;

    -- Create initial admins only on a fresh installation.
    IF EXISTS (SELECT 1 FROM dbo.AspNetUsers)
        OR EXISTS (SELECT 1 FROM dbo.AspNetRoles)
        OR EXISTS (SELECT 1 FROM dbo.Vault)
    BEGIN
        THROW 51005, 'Already initialized or partially populated. Review existing users and vaults before continuing.', 1;
    END;

    DECLARE @AdminRoleId UNIQUEIDENTIFIER = NEWID();

    INSERT INTO dbo.AspNetRoles ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
    VALUES (@AdminRoleId, N'Admin', N'ADMIN', CONVERT(NVARCHAR(36), NEWID()));

    -- Leave InvitedDate empty so the app sends invitations on startup.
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

    -- Each initial admin starts with a private vault.
    INSERT INTO dbo.Vault ([Id], [Name], [OwnerUserId], [CreatedDate], [CreatedByUserId])
    SELECT NEWID(), N'My vault', A.[Id], SYSUTCDATETIME(), A.[Id]
    FROM @Admins AS A;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
    BEGIN
        ROLLBACK TRANSACTION;
    END;

    THROW;
END CATCH;
