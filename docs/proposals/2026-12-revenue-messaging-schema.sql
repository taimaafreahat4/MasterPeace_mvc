/*
 Stock Mind additive schema proposal.
 This script has NOT been applied. Review and approve before execution.
 It creates new tables only; it does not update, delete, or overwrite existing rows.
 Run against the existing StockMindDb database after explicit approval.
*/
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.MonthlyFinancialStatements', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MonthlyFinancialStatements
    (
        StatementID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_MonthlyFinancialStatements PRIMARY KEY,
        SellerID bigint NOT NULL,
        StatementMonth date NOT NULL,
        StoreNameSnapshot nvarchar(180) NOT NULL,
        Currency char(3) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Currency DEFAULT ('JOD'),
        EligibleOrderCount int NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Orders DEFAULT (0),
        QuantitySold int NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Quantity DEFAULT (0),
        GrossProductSales decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Gross DEFAULT (0),
        DiscountAmount decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Discounts DEFAULT (0),
        RefundAmount decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Refunds DEFAULT (0),
        NetProductSales decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Net DEFAULT (0),
        CommissionRate decimal(5,4) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Rate DEFAULT (0.3000),
        CommissionAmount decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Commission DEFAULT (0),
        SellerEarnings decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Earnings DEFAULT (0),
        SettledAmount decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Settled DEFAULT (0),
        OutstandingAmount decimal(12,2) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Outstanding DEFAULT (0),
        StatementStatus nvarchar(24) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Status DEFAULT ('Pending'),
        GeneratedAt datetime2(0) NOT NULL CONSTRAINT DF_MonthlyFinancialStatements_Generated DEFAULT (SYSUTCDATETIME()),
        FinalizedAt datetime2(0) NULL,
        LastSettlementAt datetime2(0) NULL,
        CONSTRAINT FK_MonthlyFinancialStatements_Seller FOREIGN KEY (SellerID) REFERENCES dbo.SellerProfiles(SellerID),
        CONSTRAINT UQ_MonthlyFinancialStatements_SellerMonth UNIQUE (SellerID, StatementMonth),
        CONSTRAINT CK_MonthlyFinancialStatements_Month CHECK (DAY(StatementMonth) = 1),
        CONSTRAINT CK_MonthlyFinancialStatements_Rate CHECK (CommissionRate = 0.3000),
        CONSTRAINT CK_MonthlyFinancialStatements_Status CHECK (StatementStatus IN ('Pending','Finalized','Awaiting Settlement','Settled','Disputed','Adjusted'))
    );
END;

IF OBJECT_ID(N'dbo.MarketplaceCommissionEntries', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MarketplaceCommissionEntries
    (
        CommissionEntryID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_MarketplaceCommissionEntries PRIMARY KEY,
        SellerID bigint NOT NULL,
        StatementID bigint NULL,
        OrderID bigint NULL,
        OrderItemID bigint NULL,
        ProductID bigint NULL,
        SourcePaymentID bigint NULL,
        RelatedEntryID bigint NULL,
        EntryType nvarchar(16) NOT NULL,
        IdempotencyKey nvarchar(180) NOT NULL,
        StoreNameSnapshot nvarchar(180) NOT NULL,
        ProductNameSnapshot nvarchar(200) NULL,
        Currency char(3) NOT NULL CONSTRAINT DF_MarketplaceCommissionEntries_Currency DEFAULT ('JOD'),
        Quantity int NOT NULL,
        UnitPrice decimal(12,2) NOT NULL,
        GrossProductSales decimal(12,2) NOT NULL,
        DiscountAmount decimal(12,2) NOT NULL CONSTRAINT DF_MarketplaceCommissionEntries_Discount DEFAULT (0),
        RefundAmount decimal(12,2) NOT NULL CONSTRAINT DF_MarketplaceCommissionEntries_Refund DEFAULT (0),
        NetProductSales decimal(12,2) NOT NULL,
        CommissionRate decimal(5,4) NOT NULL CONSTRAINT DF_MarketplaceCommissionEntries_Rate DEFAULT (0.3000),
        CommissionAmount decimal(12,2) NOT NULL,
        SellerEarnings decimal(12,2) NOT NULL,
        PaymentStatusSnapshot nvarchar(25) NOT NULL,
        TransactionAt datetime2(0) NOT NULL,
        EligibilityAt datetime2(0) NOT NULL,
        SettlementMonth date NOT NULL,
        CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_MarketplaceCommissionEntries_Created DEFAULT (SYSUTCDATETIME()),
        CreatedByUserID bigint NULL,
        CONSTRAINT FK_MarketplaceCommissionEntries_Seller FOREIGN KEY (SellerID) REFERENCES dbo.SellerProfiles(SellerID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Statement FOREIGN KEY (StatementID) REFERENCES dbo.MonthlyFinancialStatements(StatementID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Order FOREIGN KEY (OrderID) REFERENCES dbo.Orders(OrderID),
        CONSTRAINT FK_MarketplaceCommissionEntries_OrderItem FOREIGN KEY (OrderItemID) REFERENCES dbo.OrderItems(OrderItemID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Product FOREIGN KEY (ProductID) REFERENCES dbo.Products(ProductID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Payment FOREIGN KEY (SourcePaymentID) REFERENCES dbo.Payments(PaymentID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Related FOREIGN KEY (RelatedEntryID) REFERENCES dbo.MarketplaceCommissionEntries(CommissionEntryID),
        CONSTRAINT FK_MarketplaceCommissionEntries_Creator FOREIGN KEY (CreatedByUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT UQ_MarketplaceCommissionEntries_Idempotency UNIQUE (IdempotencyKey),
        CONSTRAINT CK_MarketplaceCommissionEntries_Type CHECK (EntryType IN ('Sale','Refund','Adjustment')),
        CONSTRAINT CK_MarketplaceCommissionEntries_Rate CHECK (CommissionRate = 0.3000),
        CONSTRAINT CK_MarketplaceCommissionEntries_Month CHECK (DAY(SettlementMonth) = 1)
    );
    CREATE INDEX IX_MarketplaceCommissionEntries_SellerMonth ON dbo.MarketplaceCommissionEntries(SellerID, SettlementMonth, EligibilityAt);
    CREATE INDEX IX_MarketplaceCommissionEntries_OrderItem ON dbo.MarketplaceCommissionEntries(OrderItemID) WHERE OrderItemID IS NOT NULL;
END;

IF OBJECT_ID(N'dbo.SettlementReceipts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SettlementReceipts
    (
        SettlementReceiptID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SettlementReceipts PRIMARY KEY,
        StatementID bigint NOT NULL,
        Amount decimal(12,2) NOT NULL,
        Currency char(3) NOT NULL CONSTRAINT DF_SettlementReceipts_Currency DEFAULT ('JOD'),
        PaymentMethod nvarchar(40) NOT NULL,
        ExternalReference nvarchar(180) NULL,
        ReceiptStatus nvarchar(16) NOT NULL CONSTRAINT DF_SettlementReceipts_Status DEFAULT ('Pending'),
        Notes nvarchar(1000) NULL,
        RecordedByUserID bigint NOT NULL,
        RecordedAt datetime2(0) NOT NULL CONSTRAINT DF_SettlementReceipts_Recorded DEFAULT (SYSUTCDATETIME()),
        ConfirmedByUserID bigint NULL,
        ConfirmedAt datetime2(0) NULL,
        CONSTRAINT FK_SettlementReceipts_Statement FOREIGN KEY (StatementID) REFERENCES dbo.MonthlyFinancialStatements(StatementID),
        CONSTRAINT FK_SettlementReceipts_Recorder FOREIGN KEY (RecordedByUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_SettlementReceipts_Confirmer FOREIGN KEY (ConfirmedByUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_SettlementReceipts_Amount CHECK (Amount > 0),
        CONSTRAINT CK_SettlementReceipts_Status CHECK (ReceiptStatus IN ('Pending','Confirmed','Rejected'))
    );
    CREATE INDEX IX_SettlementReceipts_StatementStatus ON dbo.SettlementReceipts(StatementID, ReceiptStatus, RecordedAt);
END;

IF OBJECT_ID(N'dbo.SellerConversations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SellerConversations
    (
        ConversationID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SellerConversations PRIMARY KEY,
        SellerID bigint NOT NULL,
        AssignedAdminUserID bigint NULL,
        Subject nvarchar(180) NOT NULL,
        Category nvarchar(32) NOT NULL,
        ConversationStatus nvarchar(24) NOT NULL CONSTRAINT DF_SellerConversations_Status DEFAULT ('Open'),
        RelatedStatementID bigint NULL,
        RelatedOrderID bigint NULL,
        RelatedProductID bigint NULL,
        CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_SellerConversations_Created DEFAULT (SYSUTCDATETIME()),
        UpdatedAt datetime2(0) NOT NULL CONSTRAINT DF_SellerConversations_Updated DEFAULT (SYSUTCDATETIME()),
        ArchivedAt datetime2(0) NULL,
        CONSTRAINT FK_SellerConversations_Seller FOREIGN KEY (SellerID) REFERENCES dbo.SellerProfiles(SellerID),
        CONSTRAINT FK_SellerConversations_Admin FOREIGN KEY (AssignedAdminUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_SellerConversations_Statement FOREIGN KEY (RelatedStatementID) REFERENCES dbo.MonthlyFinancialStatements(StatementID),
        CONSTRAINT FK_SellerConversations_Order FOREIGN KEY (RelatedOrderID) REFERENCES dbo.Orders(OrderID),
        CONSTRAINT FK_SellerConversations_Product FOREIGN KEY (RelatedProductID) REFERENCES dbo.Products(ProductID),
        CONSTRAINT CK_SellerConversations_Category CHECK (Category IN ('General Inquiry','Commission Clarification','Monthly Settlement','Payment Issue','Product Issue','Order Issue','Store Issue','Policy Violation','AI Subscription Issue','Other')),
        CONSTRAINT CK_SellerConversations_Status CHECK (ConversationStatus IN ('Open','Awaiting Admin Reply','Awaiting Seller Reply','Resolved','Closed'))
    );
    CREATE INDEX IX_SellerConversations_SellerStatus ON dbo.SellerConversations(SellerID, ConversationStatus, UpdatedAt DESC);
END;

IF OBJECT_ID(N'dbo.SellerConversationMessages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SellerConversationMessages
    (
        MessageID bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SellerConversationMessages PRIMARY KEY,
        ConversationID bigint NOT NULL,
        SenderUserID bigint NOT NULL,
        SenderRole nvarchar(12) NOT NULL,
        MessageContent nvarchar(4000) NOT NULL,
        SentAt datetime2(0) NOT NULL CONSTRAINT DF_SellerConversationMessages_Sent DEFAULT (SYSUTCDATETIME()),
        ReadByAdminAt datetime2(0) NULL,
        ReadBySellerAt datetime2(0) NULL,
        CONSTRAINT FK_SellerConversationMessages_Conversation FOREIGN KEY (ConversationID) REFERENCES dbo.SellerConversations(ConversationID),
        CONSTRAINT FK_SellerConversationMessages_Sender FOREIGN KEY (SenderUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_SellerConversationMessages_Role CHECK (SenderRole IN ('admin','seller')),
        CONSTRAINT CK_SellerConversationMessages_Content CHECK (LEN(LTRIM(RTRIM(MessageContent))) > 0)
    );
    CREATE INDEX IX_SellerConversationMessages_Conversation ON dbo.SellerConversationMessages(ConversationID, SentAt);
    CREATE INDEX IX_SellerConversationMessages_AdminUnread ON dbo.SellerConversationMessages(ReadByAdminAt, SentAt) WHERE SenderRole = 'seller' AND ReadByAdminAt IS NULL;
    CREATE INDEX IX_SellerConversationMessages_SellerUnread ON dbo.SellerConversationMessages(ReadBySellerAt, SentAt) WHERE SenderRole = 'admin' AND ReadBySellerAt IS NULL;
END;

COMMIT TRANSACTION;
