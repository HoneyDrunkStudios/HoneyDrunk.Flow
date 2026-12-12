-- "One row is one run of one workflow definition, with where it stands."
-- Text that is compared or pattern-checked uses a binary collation, so it matches by exact value as the provider
-- requires, and a check such as [a-z] cannot be satisfied by an upper-case letter. Free text (the correlation and
-- causation identities, the JSON documents) uses the database's own collation: nothing compares it.
-- Keep this file and the provider's Entity Framework mapping in step: a change to one is a change to the other.

CREATE TABLE [flow].[WorkflowInstance] (
    [Id]              varchar(128)   COLLATE Latin1_General_100_BIN2 NOT NULL,
    [WorkflowName]    varchar(64)    COLLATE Latin1_General_100_BIN2 NOT NULL,
    [WorkflowVersion] int            NOT NULL,
    [Status]          varchar(12)    COLLATE Latin1_General_100_BIN2 NOT NULL,
    [CurrentStep]     int            NOT NULL,
    [CurrentStepName] varchar(64)    COLLATE Latin1_General_100_BIN2 NULL,
    [Attempt]         int            NOT NULL,
    [IsStepInFlight]  bit            NOT NULL,
    [Code]            varchar(64)    COLLATE Latin1_General_100_BIN2 NULL,
    [InputJson]       nvarchar(4000) NULL,
    [StepsJson]       nvarchar(max)  NOT NULL,
    [CorrelationId]   nvarchar(128)  NOT NULL,
    [CausationId]     nvarchar(128)  NULL,
    [CreatedAt]       datetimeoffset(7) NOT NULL,
    [ModifiedAt]      datetimeoffset(7) NOT NULL,
    [Revision]        bigint         NOT NULL,
    CONSTRAINT [PK_WorkflowInstance] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_WorkflowInstance_Id_Format] CHECK ([Id] LIKE '[a-z0-9]%' AND [Id] NOT LIKE '%[^a-z0-9._:-]%'),
    CONSTRAINT [CK_WorkflowInstance_WorkflowName_Format] CHECK ([WorkflowName] LIKE '[a-z0-9]%' AND [WorkflowName] NOT LIKE '%[^a-z0-9._:-]%'),
    CONSTRAINT [CK_WorkflowInstance_WorkflowVersion] CHECK ([WorkflowVersion] >= 1),
    -- The pattern also refuses a trailing space, which a comparison with the eight words would ignore.
    CONSTRAINT [CK_WorkflowInstance_Status] CHECK (
        [Status] IN ('running', 'waiting', 'paused', 'failing', 'cancelling', 'completed', 'failed', 'cancelled')
        AND [Status] NOT LIKE '%[^a-z]%'),
    CONSTRAINT [CK_WorkflowInstance_CurrentStep] CHECK ([CurrentStep] BETWEEN 0 AND 32),
    CONSTRAINT [CK_WorkflowInstance_CurrentStepName_Format] CHECK ([CurrentStepName] IS NULL OR ([CurrentStepName] LIKE '[a-z0-9]%' AND [CurrentStepName] NOT LIKE '%[^a-z0-9._:-]%')),
    -- No step is next exactly when the instance is completed.
    CONSTRAINT [CK_WorkflowInstance_CurrentStepName] CHECK (([Status] = 'completed' AND [CurrentStepName] IS NULL) OR ([Status] <> 'completed' AND [CurrentStepName] IS NOT NULL)),
    CONSTRAINT [CK_WorkflowInstance_Attempt] CHECK ([Attempt] >= 0),
    -- A step can be in flight only while the instance is running or paused. A pause keeps the mark of a step in flight, and the call that was running that step loses its next save.
    CONSTRAINT [CK_WorkflowInstance_InFlight] CHECK ([IsStepInFlight] = 0 OR [Status] IN ('running', 'paused')),
    -- A code is required for every status that waits on something or ends for a reason, and absent once completed.
    CONSTRAINT [CK_WorkflowInstance_Code] CHECK (
        NOT ([Status] IN ('waiting', 'paused', 'failing', 'cancelling', 'failed', 'cancelled') AND [Code] IS NULL)
        AND NOT ([Status] = 'completed' AND [Code] IS NOT NULL)),
    CONSTRAINT [CK_WorkflowInstance_Code_Format] CHECK ([Code] IS NULL OR ([Code] LIKE '[a-z0-9_]%' AND [Code] NOT LIKE '%[^a-z0-9_]%')),
    -- ISJSON accepts scalars and arrays, and on every supported version only the one-argument form exists, so the
    -- first character must be the opening brace of an object. The provider writes no leading space.
    CONSTRAINT [CK_WorkflowInstance_InputJson] CHECK ([InputJson] IS NULL OR (ISJSON([InputJson]) = 1 AND LEFT([InputJson], 1) = N'{')),
    -- nvarchar stores two bytes a character, so 1,048,576 bytes is 524,288 characters; the provider's own bound of
    -- 524,288 UTF-8 bytes always fits inside it.
    CONSTRAINT [CK_WorkflowInstance_StepsJson] CHECK (ISJSON([StepsJson]) = 1 AND DATALENGTH([StepsJson]) <= 1048576),
    -- A save by a host whose clock runs behind another's is held at the creation time by the provider.
    CONSTRAINT [CK_WorkflowInstance_ModifiedAt] CHECK ([ModifiedAt] >= [CreatedAt]),
    CONSTRAINT [CK_WorkflowInstance_Revision] CHECK ([Revision] >= 1)
);
GO

-- No other index: the only read is by Id, which the primary key serves. Nothing here lists or filters instances.

EXECUTE sp_addextendedproperty @name = N'MS_Description',
    @value = N'One run of one workflow definition, with where it stands. Mutable: every save replaces the row, and a save succeeds only when Revision still equals the value the caller read (compare-and-set). History: none; the row is the current standing, and StepsJson is its own log. Growth: one row per started instance, kept until the host deletes it through IWorkflowState.DeleteAsync. Classification: the host''s, because InputJson and StepsJson hold host data; Restricted until the host states a lower tier.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The host''s instance id: 1 to 128 characters of a-z, 0-9, ''.'', ''_'', '':'' or ''-'', starting with a-z or 0-9, compared by exact value. Chosen by the host when it starts the instance; not generated here, because the id is the only way an instance is looked up.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'Id';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The name of the workflow definition the instance was started under: 1 to 64 characters of a-z, 0-9, ''.'', ''_'', '':'' or ''-'', starting with a-z or 0-9. Never changes after the row is created.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'WorkflowName';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The version of that definition, 1 or more, as the host registered it. Never changes after the row is created.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'WorkflowVersion';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'Where the instance is in its life, as one of eight lower-case words: running, waiting, paused, failing, cancelling, completed, failed or cancelled. The last three are final.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'Status';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The zero-based index of the step in flight or next to run, 0 to 32; the number of steps the definition has once the instance is completed.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'CurrentStep';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The name of that step in the definition as it stood at the last save, 1 to 64 characters of a-z, 0-9, ''.'', ''_'', '':'' or ''-'', starting with a-z or 0-9. Null means no step is next, and it is null exactly when the status is completed.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'CurrentStepName';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'How many times the current step has been executed so far, 0 or more; it counts the retries of that step.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'Attempt';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'1 when the current step was started and has not yet reported its result, otherwise 0. Only a running or paused instance can have a step in flight.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'IsStepInFlight';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'A short machine code, 1 to 64 characters of a-z, 0-9 or ''_'': what a waiting instance waits for, or why it was paused, cancelled or failed. Null while the instance runs normally and once it is completed; every other status requires one.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'Code';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The input the instance was started with, as the text of one JSON object of at most 4,000 characters. Null means the start gave no input. Host data.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'InputJson';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The completed steps in order, as one JSON array (JSON because it is a frozen record of completed steps, read and written whole and never filtered or joined): for each, its name, execution id, output, completed instant and compensated instant (UTC, ISO 8601). Empty array until a step completes. At most 1,048,576 bytes as stored, which is 524,288 UTF-16 characters. Host data.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'StepsJson';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The identity the start carried so work that belongs together can be traced across hosts: 1 to 128 characters with no control character, supplied by the host. It names no row of this database. Set once at the start.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'CorrelationId';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The identity of the message or action that caused the start: 1 to 128 characters with no control character, supplied by the host. It names no row of this database. Null means the start named none.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'CausationId';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The instant the instance was created, in UTC, by the creating host''s clock. Never changes.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'CreatedAt';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The instant of the last save, in UTC, by the saving host''s clock, set by the provider on every save. Never earlier than CreatedAt: the provider holds it there when a clock ran backward.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'ModifiedAt';
GO
EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The optimistic concurrency token: 1 when the row is created, plus 1 on every save. A save succeeds only when the stored value equals the one the caller read. Chosen over rowversion so the same rule runs on SQLite.',
    @level0type = N'SCHEMA', @level0name = N'flow', @level1type = N'TABLE', @level1name = N'WorkflowInstance', @level2type = N'COLUMN', @level2name = N'Revision';
GO
