-- Database users of the processes' managed identities, with the least each one needs (ADRs 0017 and 0019). Run by
-- the operator, the server's Entra administrator; the names are those of the identities in main.bicep.
--
-- Idempotent. Run it once before the first migration, so the migration's user exists, and once after it, because the
-- worker's ALTER on Articles needs the table.

IF DATABASE_PRINCIPAL_ID('id-article-monitor-migrate') IS NULL
    CREATE USER [id-article-monitor-migrate] FROM EXTERNAL PROVIDER;
IF DATABASE_PRINCIPAL_ID('id-article-monitor-api') IS NULL
    CREATE USER [id-article-monitor-api] FROM EXTERNAL PROVIDER;
IF DATABASE_PRINCIPAL_ID('id-article-monitor-worker') IS NULL
    CREATE USER [id-article-monitor-worker] FROM EXTERNAL PROVIDER;

-- Only the migration changes the schema.
ALTER ROLE db_ddladmin ADD MEMBER [id-article-monitor-migrate];
ALTER ROLE db_datareader ADD MEMBER [id-article-monitor-migrate];
ALTER ROLE db_datawriter ADD MEMBER [id-article-monitor-migrate];

ALTER ROLE db_datareader ADD MEMBER [id-article-monitor-api];
ALTER ROLE db_datawriter ADD MEMBER [id-article-monitor-api];

ALTER ROLE db_datareader ADD MEMBER [id-article-monitor-worker];
ALTER ROLE db_datawriter ADD MEMBER [id-article-monitor-worker];
-- The database size metric reads sys.database_files and FILEPROPERTY.
GRANT VIEW DATABASE STATE TO [id-article-monitor-worker];
-- The retention compacts the articles' LOB space with ALTER INDEX ... REORGANIZE.
IF OBJECT_ID('dbo.Articles') IS NOT NULL
    GRANT ALTER ON OBJECT::dbo.Articles TO [id-article-monitor-worker];
