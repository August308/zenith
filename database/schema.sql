IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [FullName] nvarchar(128) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(max) NOT NULL,
        [RefreshToken] nvarchar(max) NULL,
        [RefreshTokenExpiry] datetime2 NULL,
        [PasswordResetToken] nvarchar(max) NULL,
        [PasswordResetTokenExpiry] datetime2 NULL,
        [AvatarUrl] nvarchar(max) NULL,
        [XpPoints] int NOT NULL,
        [Level] int NOT NULL,
        [LastLogin] datetime2 NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [Documents] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Title] nvarchar(256) NOT NULL,
        [FilePath] nvarchar(max) NOT NULL,
        [FileType] nvarchar(10) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [Status] int NOT NULL,
        [Summary] nvarchar(max) NULL,
        [TotalChunks] int NOT NULL,
        [ErrorMessage] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Documents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Documents_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [UserActivityLogs] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Action] nvarchar(max) NOT NULL,
        [Timestamp] datetime2 NOT NULL,
        [MetadataJson] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_UserActivityLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserActivityLogs_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [WeaknessSnapshots] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [SnapshotDate] datetime2 NOT NULL,
        [WeakTopicsJson] nvarchar(max) NULL,
        [TopicScoresJson] nvarchar(max) NULL,
        [RiskScore] float NOT NULL,
        [RiskLevel] int NOT NULL,
        [SuggestionsJson] nvarchar(max) NULL,
        [PatternsDetectedJson] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WeaknessSnapshots] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WeaknessSnapshots_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [ChatSessions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NULL,
        [Title] nvarchar(256) NOT NULL,
        [TotalMessages] int NOT NULL,
        [LastActiveAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ChatSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChatSessions_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]),
        CONSTRAINT [FK_ChatSessions_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [DocumentChunks] (
        [Id] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NOT NULL,
        [ChunkIndex] int NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [QdrantPointId] nvarchar(max) NULL,
        [TokenCount] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_DocumentChunks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DocumentChunks_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [Flashcards] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NULL,
        [Front] nvarchar(max) NOT NULL,
        [Back] nvarchar(max) NOT NULL,
        [NextReviewAt] datetime2 NOT NULL,
        [Interval] int NOT NULL,
        [EaseFactor] float NOT NULL,
        [Repetitions] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Flashcards] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Flashcards_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]),
        CONSTRAINT [FK_Flashcards_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [Quizzes] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NULL,
        [Title] nvarchar(256) NOT NULL,
        [TotalQuestions] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Quizzes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Quizzes_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]),
        CONSTRAINT [FK_Quizzes_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [ChatMessages] (
        [Id] uniqueidentifier NOT NULL,
        [SessionId] uniqueidentifier NOT NULL,
        [Role] int NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [SourceChunksJson] nvarchar(max) NULL,
        [TokensUsed] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ChatMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChatMessages_ChatSessions_SessionId] FOREIGN KEY ([SessionId]) REFERENCES [ChatSessions] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [Questions] (
        [Id] uniqueidentifier NOT NULL,
        [QuizId] uniqueidentifier NOT NULL,
        [Type] int NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [OptionsJson] nvarchar(max) NOT NULL,
        [CorrectAnswer] nvarchar(max) NOT NULL,
        [Explanation] nvarchar(max) NULL,
        [Topic] nvarchar(64) NOT NULL,
        [OrderIndex] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Questions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Questions_Quizzes_QuizId] FOREIGN KEY ([QuizId]) REFERENCES [Quizzes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE TABLE [QuizAttempts] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [QuizId] uniqueidentifier NOT NULL,
        [Score] int NOT NULL,
        [CorrectCount] int NOT NULL,
        [TotalCount] int NOT NULL,
        [TimeTakenSeconds] int NOT NULL,
        [AnswersJson] nvarchar(max) NOT NULL,
        [CompletedAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_QuizAttempts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_QuizAttempts_Quizzes_QuizId] FOREIGN KEY ([QuizId]) REFERENCES [Quizzes] ([Id]),
        CONSTRAINT [FK_QuizAttempts_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ChatMessages_SessionId] ON [ChatMessages] ([SessionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ChatSessions_DocumentId] ON [ChatSessions] ([DocumentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ChatSessions_UserId_LastActiveAt] ON [ChatSessions] ([UserId], [LastActiveAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_DocumentChunks_DocumentId] ON [DocumentChunks] ([DocumentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Documents_UserId_Status] ON [Documents] ([UserId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Flashcards_DocumentId] ON [Flashcards] ([DocumentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Flashcards_UserId_NextReviewAt] ON [Flashcards] ([UserId], [NextReviewAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Questions_QuizId_Topic] ON [Questions] ([QuizId], [Topic]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QuizAttempts_CompletedAt] ON [QuizAttempts] ([CompletedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QuizAttempts_QuizId] ON [QuizAttempts] ([QuizId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_QuizAttempts_UserId_QuizId_CompletedAt] ON [QuizAttempts] ([UserId], [QuizId], [CompletedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Quizzes_DocumentId] ON [Quizzes] ([DocumentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Quizzes_UserId] ON [Quizzes] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_UserActivityLogs_UserId] ON [UserActivityLogs] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_WeaknessSnapshots_UserId_SnapshotDate] ON [WeaknessSnapshots] ([UserId], [SnapshotDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260824040413_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260824040413_InitialCreate', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Flashcards] ADD [Stability] float NOT NULL DEFAULT 0.0E0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Flashcards] ADD [Difficulty] float NOT NULL DEFAULT 0.0E0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Flashcards] ADD [State] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Flashcards] ADD [LastReviewAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Flashcards] ADD [Lapses] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Questions] ADD [DifficultyLevel] int NOT NULL DEFAULT 2;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [IsAdaptive] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [AdaptiveLength] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260901000000_FsrsAndAdaptiveQuiz'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260901000000_FsrsAndAdaptiveQuiz', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260902000000_FsrsPersonalization'
)
BEGIN
    ALTER TABLE [Users] ADD [FsrsParametersJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260902000000_FsrsPersonalization'
)
BEGIN
    ALTER TABLE [Users] ADD [FsrsParametersUpdatedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260902000000_FsrsPersonalization'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260902000000_FsrsPersonalization', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [Questions] ADD [CalibratedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [Questions] ADD [CalibratedDifficulty] float NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [Questions] ADD [CalibrationSampleSize] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [IsMockExam] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [TimeLimitSeconds] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [ChatSessions] ADD [IsSocratic] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    ALTER TABLE [ChatMessages] ADD [GroundednessJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    CREATE TABLE [DocumentNotes] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NOT NULL,
        [ChunkIndex] int NOT NULL,
        [SelectedText] nvarchar(1000) NOT NULL,
        [Content] nvarchar(2000) NULL,
        [ColorTag] nvarchar(16) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_DocumentNotes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DocumentNotes_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DocumentNotes_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    CREATE INDEX [IX_DocumentNotes_DocumentId] ON [DocumentNotes] ([DocumentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    CREATE INDEX [IX_DocumentNotes_UserId_DocumentId_ChunkIndex] ON [DocumentNotes] ([UserId], [DocumentId], [ChunkIndex]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260903000000_NotesCalibrationMockExamSocratic'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260903000000_NotesCalibrationMockExamSocratic', N'8.0.10');
END;
GO

COMMIT;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260904000000_FullTextSearchIndex'
)
BEGIN

    IF SERVERPROPERTY('IsFullTextInstalled') = 1
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = 'ZenithFullTextCatalog')
            EXEC(N'CREATE FULLTEXT CATALOG ZenithFullTextCatalog');

        -- KEY INDEX phải là một chỉ mục DUY NHẤT, MỘT CỘT, KHÔNG NULL. Khoá chính
        -- PK_DocumentChunks (cột Id, kiểu uniqueidentifier) thoả cả ba; tên lấy từ
        -- migration InitialCreate và không được đổi ở đâu khác.
        IF NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes
                       WHERE object_id = OBJECT_ID('dbo.DocumentChunks'))
            EXEC(N'CREATE FULLTEXT INDEX ON dbo.DocumentChunks(Content)
                   KEY INDEX PK_DocumentChunks
                   ON ZenithFullTextCatalog
                   WITH CHANGE_TRACKING AUTO');
    END

END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260904000000_FullTextSearchIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260904000000_FullTextSearchIndex', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260907000000_ActivityLogIndex'
)
BEGIN
    CREATE INDEX [IX_UserActivityLogs_UserId_Timestamp] ON [UserActivityLogs] ([UserId], [Timestamp]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260907000000_ActivityLogIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260907000000_ActivityLogIndex', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911000000_StudyReminders'
)
BEGIN
    CREATE TABLE [StudyReminders] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [TargetKind] nvarchar(20) NOT NULL,
        [TargetId] uniqueidentifier NULL,
        [Url] nvarchar(300) NOT NULL,
        [DueAtUtc] datetime2 NOT NULL,
        [Repeat] int NOT NULL,
        [Note] nvarchar(500) NULL,
        [DoneAtUtc] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_StudyReminders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudyReminders_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911000000_StudyReminders'
)
BEGIN
    CREATE INDEX [IX_StudyReminders_UserId_DueAtUtc] ON [StudyReminders] ([UserId], [DueAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911000000_StudyReminders'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260911000000_StudyReminders', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000000_UserRoles'
)
BEGIN
    ALTER TABLE [Users] ADD [Role] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000000_UserRoles'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260912000000_UserRoles', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    ALTER TABLE [Documents] ADD [CourseId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [CourseId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [IsPublished] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_Documents_CourseId] ON [Documents] ([CourseId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_Quizzes_CourseId] ON [Quizzes] ([CourseId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE TABLE [Courses] (
        [Id] uniqueidentifier NOT NULL,
        [Title] nvarchar(150) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [CreatedByUserId] uniqueidentifier NOT NULL,
        [IsPublished] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Courses] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE TABLE [Enrollments] (
        [Id] uniqueidentifier NOT NULL,
        [CourseId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Enrollments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Enrollments_Courses_CourseId] FOREIGN KEY ([CourseId]) REFERENCES [Courses] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Enrollments_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Enrollments_CourseId_UserId] ON [Enrollments] ([CourseId], [UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_Enrollments_UserId] ON [Enrollments] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE TABLE [StudentAlerts] (
        [Id] uniqueidentifier NOT NULL,
        [ToUserId] uniqueidentifier NOT NULL,
        [FromUserId] uniqueidentifier NOT NULL,
        [CourseId] uniqueidentifier NULL,
        [Title] nvarchar(150) NOT NULL,
        [Body] nvarchar(1000) NOT NULL,
        [ActionUrl] nvarchar(300) NULL,
        [ReadAtUtc] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_StudentAlerts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudentAlerts_Users_ToUserId] FOREIGN KEY ([ToUserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_StudentAlerts_ToUserId_ReadAtUtc] ON [StudentAlerts] ([ToUserId], [ReadAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE TABLE [SupportThreads] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Kind] int NOT NULL,
        [Status] int NOT NULL,
        [Subject] nvarchar(150) NOT NULL,
        [LastMessageAtUtc] datetime2 NOT NULL,
        [UserUnread] bit NOT NULL,
        [AdminUnread] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_SupportThreads] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SupportThreads_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_SupportThreads_UserId] ON [SupportThreads] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_SupportThreads_LastMessageAtUtc] ON [SupportThreads] ([LastMessageAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE TABLE [SupportMessages] (
        [Id] uniqueidentifier NOT NULL,
        [ThreadId] uniqueidentifier NOT NULL,
        [SenderId] uniqueidentifier NOT NULL,
        [FromAdmin] bit NOT NULL,
        [Body] nvarchar(2000) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_SupportMessages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SupportMessages_SupportThreads_ThreadId] FOREIGN KEY ([ThreadId]) REFERENCES [SupportThreads] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    CREATE INDEX [IX_SupportMessages_ThreadId] ON [SupportMessages] ([ThreadId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260912000001_CoursesAlertsSupport'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260912000001_CoursesAlertsSupport', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918000000_ResponseDiagnostics'
)
BEGIN
    ALTER TABLE [QuizAttempts] ADD [RanOutOfTime] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918000000_ResponseDiagnostics'
)
BEGIN
    ALTER TABLE [QuizAttempts] ADD [QuestionTimingsJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918000000_ResponseDiagnostics'
)
BEGIN
    ALTER TABLE [Users] ADD [RowVersion] rowversion NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918000000_ResponseDiagnostics'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260918000000_ResponseDiagnostics', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260920000000_SnapshotScaleVersion'
)
BEGIN
    ALTER TABLE [WeaknessSnapshots] ADD [ScaleVersion] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260920000000_SnapshotScaleVersion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260920000000_SnapshotScaleVersion', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE TABLE [WordPacks] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NULL,
        [Name] nvarchar(200) NOT NULL,
        [Request] nvarchar(500) NULL,
        [RawCount] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WordPacks] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE TABLE [WordPackItems] (
        [Id] uniqueidentifier NOT NULL,
        [WordPackId] uniqueidentifier NOT NULL,
        [Prompt] nvarchar(500) NOT NULL,
        [Answer] nvarchar(50) NOT NULL,
        [Hint] nvarchar(200) NULL,
        [OrderIndex] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WordPackItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WordPackItems_WordPacks_WordPackId] FOREIGN KEY ([WordPackId]) REFERENCES [WordPacks] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE TABLE [WordShooterRuns] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [WordPackId] uniqueidentifier NOT NULL,
        [Score] int NOT NULL,
        [Hits] int NOT NULL,
        [Misses] int NOT NULL,
        [MaxLevel] int NOT NULL,
        [DurationSeconds] int NOT NULL,
        [IsDuel] bit NOT NULL,
        [MissedJson] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WordShooterRuns] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WordShooterRuns_WordPacks_WordPackId] FOREIGN KEY ([WordPackId]) REFERENCES [WordPacks] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE INDEX [IX_WordPacks_UserId_IsActive] ON [WordPacks] ([UserId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE INDEX [IX_WordPackItems_WordPackId_OrderIndex] ON [WordPackItems] ([WordPackId], [OrderIndex]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE INDEX [IX_WordShooterRuns_UserId_CreatedAt] ON [WordShooterRuns] ([UserId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    CREATE INDEX [IX_WordShooterRuns_WordPackId] ON [WordShooterRuns] ([WordPackId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260929000000_WordShooter'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260929000000_WordShooter', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    ALTER TABLE [Documents] ADD [StudyBriefJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    ALTER TABLE [ChatSessions] ADD [CourseId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE TABLE [EvalQuestions] (
        [Id] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NOT NULL,
        [Question] nvarchar(1000) NOT NULL,
        [ExpectedAnswer] nvarchar(2000) NOT NULL,
        [ExpectedChunkIndex] int NOT NULL,
        [IsSynthetic] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_EvalQuestions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_EvalQuestions_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE TABLE [EvalRuns] (
        [Id] uniqueidentifier NOT NULL,
        [DocumentId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [TotalQuestions] int NOT NULL,
        [DoneQuestions] int NOT NULL,
        [ResultJson] nvarchar(max) NULL,
        [ErrorMessage] nvarchar(1000) NULL,
        [FinishedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_EvalRuns] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_EvalRuns_Documents_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [Documents] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE TABLE [QuizStarts] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [QuizId] uniqueidentifier NOT NULL,
        [StartedAt] datetime2 NOT NULL,
        [ConsumedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_QuizStarts] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE INDEX [IX_EvalQuestions_DocumentId_ExpectedChunkIndex] ON [EvalQuestions] ([DocumentId], [ExpectedChunkIndex]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE INDEX [IX_EvalRuns_DocumentId_CreatedAt] ON [EvalRuns] ([DocumentId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    CREATE INDEX [IX_QuizStarts_UserId_QuizId_ConsumedAt] ON [QuizStarts] ([UserId], [QuizId], [ConsumedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261007000000_EvalExamClockStudyBrief'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261007000000_EvalExamClockStudyBrief', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE TABLE [BankQuestions] (
        [Id] uniqueidentifier NOT NULL,
        [Content] nvarchar(2000) NOT NULL,
        [CorrectAnswer] nvarchar(1000) NOT NULL,
        [CourseId] uniqueidentifier NULL,
        [Explanation] nvarchar(2000) NULL,
        [FixedOptionOrder] bit NOT NULL,
        [Level] int NOT NULL,
        [OptionsJson] nvarchar(max) NOT NULL,
        [OwnerId] uniqueidentifier NOT NULL,
        [SourceQuestionId] uniqueidentifier NULL,
        [Status] nvarchar(20) NOT NULL,
        [Topic] nvarchar(120) NOT NULL,
        [Type] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_BankQuestions] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE TABLE [ExamPapers] (
        [Id] uniqueidentifier NOT NULL,
        [BlueprintJson] nvarchar(max) NOT NULL,
        [CourseId] uniqueidentifier NULL,
        [DurationMinutes] int NOT NULL,
        [OwnerId] uniqueidentifier NOT NULL,
        [Seed] bigint NOT NULL,
        [ShuffleOptions] bit NOT NULL,
        [ShuffleQuestions] bit NOT NULL,
        [Subject] nvarchar(200) NULL,
        [Title] nvarchar(200) NOT NULL,
        [VersionCount] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ExamPapers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE TABLE [ExamPaperItems] (
        [Id] uniqueidentifier NOT NULL,
        [BankQuestionId] uniqueidentifier NULL,
        [Content] nvarchar(2000) NOT NULL,
        [CorrectAnswer] nvarchar(1000) NOT NULL,
        [ExamPaperId] uniqueidentifier NOT NULL,
        [Explanation] nvarchar(2000) NULL,
        [FixedOptionOrder] bit NOT NULL,
        [Level] int NOT NULL,
        [OptionsJson] nvarchar(max) NOT NULL,
        [OrderIndex] int NOT NULL,
        [Points] float NOT NULL,
        [Topic] nvarchar(120) NOT NULL,
        [Type] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ExamPaperItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamPaperItems_ExamPapers_ExamPaperId] FOREIGN KEY ([ExamPaperId]) REFERENCES [ExamPapers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE TABLE [ExamSessions] (
        [Id] uniqueidentifier NOT NULL,
        [AccessCode] nvarchar(12) NOT NULL,
        [ClosesAt] datetime2 NOT NULL,
        [CourseId] uniqueidentifier NULL,
        [CreatedByUserId] uniqueidentifier NOT NULL,
        [DurationMinutes] int NOT NULL,
        [ExamPaperId] uniqueidentifier NOT NULL,
        [IsCancelled] bit NOT NULL,
        [OpensAt] datetime2 NOT NULL,
        [ShowResultImmediately] bit NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ExamSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamSessions_ExamPapers_ExamPaperId] FOREIGN KEY ([ExamPaperId]) REFERENCES [ExamPapers] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE TABLE [ExamSubmissions] (
        [Id] uniqueidentifier NOT NULL,
        [AnswersJson] nvarchar(max) NOT NULL,
        [AutoSubmitted] bit NOT NULL,
        [CorrectCount] int NOT NULL,
        [ExamSessionId] uniqueidentifier NOT NULL,
        [RowVersion] rowversion NULL,
        [Score] float NOT NULL,
        [StartedAt] datetime2 NOT NULL,
        [SubmittedAt] datetime2 NULL,
        [TotalCount] int NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [VersionNo] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ExamSubmissions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamSubmissions_ExamSessions_ExamSessionId] FOREIGN KEY ([ExamSessionId]) REFERENCES [ExamSessions] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_BankQuestions_CourseId_Status_Level] ON [BankQuestions] ([CourseId], [Status], [Level]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_BankQuestions_OwnerId] ON [BankQuestions] ([OwnerId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_BankQuestions_SourceQuestionId] ON [BankQuestions] ([SourceQuestionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamPapers_OwnerId_CreatedAt] ON [ExamPapers] ([OwnerId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamPaperItems_ExamPaperId_OrderIndex] ON [ExamPaperItems] ([ExamPaperId], [OrderIndex]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamSessions_AccessCode] ON [ExamSessions] ([AccessCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamSessions_ExamPaperId] ON [ExamSessions] ([ExamPaperId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamSessions_CourseId_ClosesAt] ON [ExamSessions] ([CourseId], [ClosesAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE INDEX [IX_ExamSubmissions_UserId] ON [ExamSubmissions] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ExamSubmissions_ExamSessionId_UserId] ON [ExamSubmissions] ([ExamSessionId], [UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261008000000_ExamSystem'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261008000000_ExamSystem', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261021000000_DocumentMindMap'
)
BEGIN
    ALTER TABLE [Documents] ADD [MindMapJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261021000000_DocumentMindMap'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261021000000_DocumentMindMap', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022000000_ContextualAudioOverview'
)
BEGIN
    ALTER TABLE [DocumentChunks] ADD [Context] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022000000_ContextualAudioOverview'
)
BEGIN
    ALTER TABLE [Documents] ADD [AudioOverviewJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261022000000_ContextualAudioOverview'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261022000000_ContextualAudioOverview', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261025021657_DropRedundantActivityLogIndex'
)
BEGIN
    DROP INDEX [IX_UserActivityLogs_UserId] ON [UserActivityLogs];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261025021657_DropRedundantActivityLogIndex'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261025021657_DropRedundantActivityLogIndex', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261025084537_DocumentTextFormatVersion'
)
BEGIN
    ALTER TABLE [Documents] ADD [TextFormatVersion] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261025084537_DocumentTextFormatVersion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261025084537_DocumentTextFormatVersion', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026134639_WeaknessRemediation'
)
BEGIN
    ALTER TABLE [Questions] ADD [CognitiveLevel] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026134639_WeaknessRemediation'
)
BEGIN
    CREATE TABLE [WeaknessCases] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Topic] nvarchar(120) NOT NULL,
        [DocumentId] uniqueidentifier NULL,
        [Factor] int NOT NULL,
        [Stage] int NOT NULL,
        [EvidenceJson] nvarchar(max) NULL,
        [PoolQuizId] uniqueidentifier NULL,
        [LessonText] nvarchar(max) NULL,
        [LessonAttempt] int NOT NULL,
        [ExplanationText] nvarchar(4000) NULL,
        [ExplanationScore] int NULL,
        [ExplanationFeedback] nvarchar(2000) NULL,
        [CheckRound] int NOT NULL,
        [NextCheckAt] datetime2 NULL,
        [PendingCheckJson] nvarchar(2000) NULL,
        [LastCheckAt] datetime2 NULL,
        [MasteredAt] datetime2 NULL,
        [RelapseCount] int NOT NULL,
        [RoteFlag] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WeaknessCases] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026134639_WeaknessRemediation'
)
BEGIN
    CREATE INDEX [IX_WeaknessCases_UserId_NextCheckAt] ON [WeaknessCases] ([UserId], [NextCheckAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026134639_WeaknessRemediation'
)
BEGIN
    CREATE INDEX [IX_WeaknessCases_UserId_Stage] ON [WeaknessCases] ([UserId], [Stage]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026134639_WeaknessRemediation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261026134639_WeaknessRemediation', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126015058_Dot45ChongGianLan'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [RetryOfAttemptId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126015058_Dot45ChongGianLan'
)
BEGIN
    ALTER TABLE [QuizStarts] ADD [AdaptiveAnswersJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126015058_Dot45ChongGianLan'
)
BEGIN
    ALTER TABLE [QuizStarts] ADD [ServedQuestionId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126015058_Dot45ChongGianLan'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Quizzes_UserId_RetryOfAttemptId] ON [Quizzes] ([UserId], [RetryOfAttemptId]) WHERE [RetryOfAttemptId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126015058_Dot45ChongGianLan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126015058_Dot45ChongGianLan', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130055143_Dot46BangChungHoc'
)
BEGIN
    ALTER TABLE [QuizAttempts] ADD [ConfidenceJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130055143_Dot46BangChungHoc'
)
BEGIN
    ALTER TABLE [Questions] ADD [DistractorNotesJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130055143_Dot46BangChungHoc'
)
BEGIN
    ALTER TABLE [Questions] ADD [SourceQuestionId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130055143_Dot46BangChungHoc'
)
BEGIN
    CREATE INDEX [IX_Questions_SourceQuestionId] ON [Questions] ([SourceQuestionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130055143_Dot46BangChungHoc'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130055143_Dot46BangChungHoc', N'8.0.10');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE TABLE [TokenTopUpOrders] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TxnRef] nvarchar(32) NOT NULL,
        [PackageCode] nvarchar(20) NOT NULL,
        [AmountVnd] bigint NOT NULL,
        [Tokens] bigint NOT NULL,
        [Provider] nvarchar(16) NOT NULL,
        [Status] int NOT NULL,
        [PaidAtUtc] datetime2 NULL,
        [ProviderTransactionNo] nvarchar(40) NULL,
        [BankCode] nvarchar(20) NULL,
        [ResponseCode] nvarchar(8) NULL,
        [Note] nvarchar(200) NULL,
        [CreatedByAdminId] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TokenTopUpOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TokenTopUpOrders_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE TABLE [TokenUsageLogs] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Feature] nvarchar(40) NOT NULL,
        [PromptTokens] int NOT NULL,
        [CompletionTokens] int NOT NULL,
        [TotalTokens] int NOT NULL,
        [FromFree] int NOT NULL,
        [FromPaid] int NOT NULL,
        [Estimated] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TokenUsageLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TokenUsageLogs_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE TABLE [TokenWallets] (
        [Id] uniqueidentifier NOT NULL,
        [PaidBalance] bigint NOT NULL,
        [WindowStartedAtUtc] datetime2 NULL,
        [WindowUsed] bigint NOT NULL,
        [WeekStartUtc] datetime2 NULL,
        [WeekUsed] bigint NOT NULL,
        [LifetimeUsed] bigint NOT NULL,
        [LifetimePurchased] bigint NOT NULL,
        [Version] uniqueidentifier NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TokenWallets] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TokenWallets_Users_Id] FOREIGN KEY ([Id]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TokenTopUpOrders_TxnRef] ON [TokenTopUpOrders] ([TxnRef]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE INDEX [IX_TokenTopUpOrders_UserId_CreatedAt] ON [TokenTopUpOrders] ([UserId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE INDEX [IX_TokenUsageLogs_CreatedAt] ON [TokenUsageLogs] ([CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    CREATE INDEX [IX_TokenUsageLogs_UserId_CreatedAt] ON [TokenUsageLogs] ([UserId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220045232_Dot55ViToken'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261220045232_Dot55ViToken', N'8.0.10');
END;
GO

COMMIT;
GO

