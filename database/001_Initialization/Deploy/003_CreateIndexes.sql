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

-- Required session settings for filtered indexes.
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET QUOTED_IDENTIFIER ON;

BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 1 OR @Step <> 2
BEGIN
    THROW 51101, 'Expected deployment 001 through step 002. Check active history and run only the next step.', 1;
END;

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

CREATE INDEX IX_AuditEvent_ActorUserId_EventDate ON dbo.AuditEvent ([ActorUserId], [EventDate]);

CREATE INDEX IX_AuditEvent_EventDate ON dbo.AuditEvent ([EventDate]);

CREATE INDEX IX_AuditEvent_TargetId_EventDate ON dbo.AuditEvent ([TargetId], [EventDate]);

CREATE INDEX IX_AuditEvent_VaultId_EventDate ON dbo.AuditEvent ([VaultId], [EventDate]);

CREATE INDEX IX_Credential_VaultId_DeletedDate_Name ON dbo.Credential ([VaultId], [DeletedDate], [Name]);

CREATE UNIQUE INDEX IX_Vault_OwnerUserId ON dbo.Vault ([OwnerUserId])
WHERE [OwnerUserId] IS NOT NULL;

CREATE INDEX IX_VaultMember_UserId ON dbo.VaultMember ([UserId]);

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (1, 3, N'003_CreateIndexes.sql');

COMMIT TRANSACTION;
