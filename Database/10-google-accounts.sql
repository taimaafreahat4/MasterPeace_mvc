SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.GoogleAccountLinks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.GoogleAccountLinks
    (
        Subject varchar(255) COLLATE Latin1_General_100_BIN2 NOT NULL,
        UserId bigint NOT NULL,
        CONSTRAINT PK_GoogleAccountLinks PRIMARY KEY (Subject),
        CONSTRAINT FK_GoogleAccountLinks_Users_UserId FOREIGN KEY (UserId) REFERENCES dbo.Users(UserID) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX IX_GoogleAccountLinks_UserId ON dbo.GoogleAccountLinks(UserId);
END;
GO
