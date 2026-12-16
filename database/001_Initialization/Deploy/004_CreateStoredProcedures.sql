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

BEGIN TRANSACTION;

DECLARE @Deployment INT = 0, @Step INT = 0;

SELECT TOP (1) @Deployment = [DeploymentNumber], @Step = [StepNumber]
FROM dbo.VaultDeploymentHistory WITH (TABLOCKX, HOLDLOCK)
WHERE [RolledBackAt] IS NULL
ORDER BY [DeploymentNumber] DESC, [StepNumber] DESC;

IF @Deployment <> 1 OR @Step <> 3
BEGIN
    THROW 51101, 'Expected deployment 001 through step 003. Check active history and run only the next step.', 1;
END;

-- CREATE PROCEDURE must start its own batch inside the deployment transaction.
EXEC sys.sp_executesql N'CREATE PROCEDURE dbo.PurgeExpiredAudit
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.AuditEvent
    WHERE [EventDate] < DATEADD(YEAR, -1, SYSUTCDATETIME());
END;';

INSERT INTO dbo.VaultDeploymentHistory ([DeploymentNumber], [StepNumber], [ScriptName])
VALUES (1, 4, N'004_CreateStoredProcedures.sql');

COMMIT TRANSACTION;
