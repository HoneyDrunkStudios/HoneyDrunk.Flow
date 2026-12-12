-- The schema that holds the workflow table of HoneyDrunk.Flow.Providers.Data.
-- Copy this file and the table file into the host's database project unchanged, and deploy this one first.
-- It does nothing when the schema already exists.

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'flow')
    EXEC (N'CREATE SCHEMA [flow]');
GO
