BEGIN TRANSACTION;
CREATE TABLE [DeliveryReceipts] (
    [Id] bigint NOT NULL IDENTITY,
    [OrderId] bigint NOT NULL,
    [BuyerId] bigint NOT NULL,
    [SellerId] bigint NULL,
    [Status] nvarchar(20) NOT NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    [SignedAtUtc] datetime2 NULL,
    [DocumentJson] nvarchar(max) NULL,
    [DocumentHash] nvarchar(64) NULL,
    [SignatureImage] varbinary(max) NULL,
    [ServerSignature] nvarchar(512) NULL,
    [SigningKeyId] nvarchar(100) NULL,
    [VerificationCode] nvarchar(48) NOT NULL,
    [IpAddress] nvarchar(64) NULL,
    [UserAgent] nvarchar(512) NULL,
    [GeoLat] decimal(10,7) NULL,
    [GeoLng] decimal(10,7) NULL,
    [Flagged] bit NOT NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_DeliveryReceipts] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryReceipts_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderID]) ON DELETE NO ACTION,
    CONSTRAINT [FK_DeliveryReceipts_Users_BuyerId] FOREIGN KEY ([BuyerId]) REFERENCES [Users] ([UserID]) ON DELETE NO ACTION
);

CREATE TABLE [DeliveryAuditLogs] (
    [Id] bigint NOT NULL IDENTITY,
    [ReceiptId] bigint NOT NULL,
    [Action] nvarchar(64) NOT NULL,
    [ActorUserId] bigint NOT NULL,
    [ActorRole] nvarchar(20) NOT NULL,
    [Ip] nvarchar(64) NOT NULL,
    [UserAgent] nvarchar(512) NOT NULL,
    [DetailsJson] nvarchar(max) NOT NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_DeliveryAuditLogs] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryAuditLogs_DeliveryReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [DeliveryReceipts] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [DeliveryEmails] (
    [Id] bigint NOT NULL IDENTITY,
    [ReceiptId] bigint NOT NULL,
    [UserId] bigint NOT NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    [SentAtUtc] datetime2 NULL,
    [NextAttemptAtUtc] datetime2 NULL,
    [Attempts] int NOT NULL,
    CONSTRAINT [PK_DeliveryEmails] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryEmails_DeliveryReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [DeliveryReceipts] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [DeliveryIssues] (
    [Id] bigint NOT NULL IDENTITY,
    [ReceiptId] bigint NOT NULL,
    [BuyerId] bigint NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_DeliveryIssues] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryIssues_DeliveryReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [DeliveryReceipts] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [DeliveryOtps] (
    [Id] bigint NOT NULL IDENTITY,
    [ReceiptId] bigint NOT NULL,
    [UserId] bigint NOT NULL,
    [CodeHash] varbinary(32) NOT NULL,
    [Salt] varbinary(32) NOT NULL,
    [ExpiresAtUtc] datetime2 NOT NULL,
    [Attempts] int NOT NULL,
    [MaxAttempts] int NOT NULL,
    [ConsumedAtUtc] datetime2 NULL,
    [Channel] nvarchar(20) NOT NULL,
    [MaskedTarget] nvarchar(255) NOT NULL,
    [Ip] nvarchar(64) NOT NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    [TokenHash] nvarchar(64) NULL,
    [SessionHash] nvarchar(64) NULL,
    [TokenExpiresAtUtc] datetime2 NULL,
    [TokenUsedAtUtc] datetime2 NULL,
    CONSTRAINT [PK_DeliveryOtps] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryOtps_DeliveryReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [DeliveryReceipts] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [DeliveryTicketMessages] (
    [Id] bigint NOT NULL IDENTITY,
    [IssueId] bigint NOT NULL,
    [ActorUserId] bigint NOT NULL,
    [ActorRole] nvarchar(20) NOT NULL,
    [Message] nvarchar(2000) NOT NULL,
    [VisibleToSellerId] bigint NULL,
    [CreatedAtUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_DeliveryTicketMessages] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_DeliveryTicketMessages_DeliveryIssues_IssueId] FOREIGN KEY ([IssueId]) REFERENCES [DeliveryIssues] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_DeliveryAuditLogs_ReceiptId_CreatedAtUtc] ON [DeliveryAuditLogs] ([ReceiptId], [CreatedAtUtc]);

CREATE UNIQUE INDEX [IX_DeliveryEmails_ReceiptId] ON [DeliveryEmails] ([ReceiptId]);

CREATE INDEX [IX_DeliveryIssues_ReceiptId] ON [DeliveryIssues] ([ReceiptId]);

CREATE INDEX [IX_DeliveryOtps_Ip_CreatedAtUtc] ON [DeliveryOtps] ([Ip], [CreatedAtUtc]);

CREATE INDEX [IX_DeliveryOtps_ReceiptId] ON [DeliveryOtps] ([ReceiptId]);

CREATE INDEX [IX_DeliveryOtps_UserId_CreatedAtUtc] ON [DeliveryOtps] ([UserId], [CreatedAtUtc]);

CREATE INDEX [IX_DeliveryReceipts_BuyerId] ON [DeliveryReceipts] ([BuyerId]);

CREATE UNIQUE INDEX [IX_DeliveryReceipts_OrderId] ON [DeliveryReceipts] ([OrderId]);

CREATE UNIQUE INDEX [IX_DeliveryReceipts_VerificationCode] ON [DeliveryReceipts] ([VerificationCode]);

CREATE INDEX [IX_DeliveryTicketMessages_IssueId] ON [DeliveryTicketMessages] ([IssueId]);

EXEC(N'CREATE OR ALTER TRIGGER dbo.TR_DeliveryReceipts_Immutable ON dbo.DeliveryReceipts
AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM deleted WHERE Status=''Signed'')
        THROW 51001, ''Signed delivery evidence is immutable.'', 1;
END')

EXEC(N'CREATE OR ALTER TRIGGER dbo.TR_DeliveryAuditLogs_AppendOnly ON dbo.DeliveryAuditLogs
AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM deleted)
        THROW 51002, ''Delivery audit records are append-only.'', 1;
END')

EXEC(N'CREATE OR ALTER TRIGGER dbo.TR_Orders_SignedDelivery ON dbo.Orders
AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.DeliveryReceipts r ON r.OrderId=i.OrderID
        WHERE r.Status=''Signed'' AND i.OrderStatus<>''delivered'')
        THROW 51003, ''An order with signed delivery evidence must remain delivered.'', 1;
END')

ALTER TABLE DeliveryReceipts ADD CONSTRAINT CK_DeliveryReceiptSigned CHECK
(Status <> 'Signed' OR (SignedAtUtc IS NOT NULL AND DocumentJson IS NOT NULL AND DocumentHash IS NOT NULL
 AND SignatureImage IS NOT NULL AND ServerSignature IS NOT NULL AND SigningKeyId IS NOT NULL));
ALTER TABLE DeliveryReceipts ADD CONSTRAINT CK_DeliveryReceiptStatus CHECK
(Status IN ('Pending','OtpSent','Signed','Disputed','Cancelled'));

INSERT INTO [__StockMindMvc2MigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261218140716_AddDeliveryReceipts', N'10.0.15');

COMMIT;
GO

