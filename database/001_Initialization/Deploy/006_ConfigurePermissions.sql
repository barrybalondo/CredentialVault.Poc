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

-- Assign the restricted application user to this role after deployment.
BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 1 OR @Step <> 5
BEGIN
    THROW 51101, 'Expected deployment 001 through step 005. Check active history and run only the next step.', 1;
END;

CREATE ROLE VaultRuntime AUTHORIZATION dbo;

GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUsers TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetRoles TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUserRoles TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUserClaims TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetRoleClaims TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUserLogins TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AspNetUserTokens TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Vault TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.VaultMember TO VaultRuntime;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Credential TO VaultRuntime;

GRANT SELECT, INSERT ON dbo.AuditEvent TO VaultRuntime;
GRANT EXECUTE ON dbo.PurgeExpiredAudit TO VaultRuntime;

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (1, 6, N'006_ConfigurePermissions.sql');

COMMIT TRANSACTION;
