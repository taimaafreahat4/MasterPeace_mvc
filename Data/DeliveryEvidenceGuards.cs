namespace StockMind.Data;
public static class DeliveryEvidenceGuards
{
    public const string OrderTrigger = """
        CREATE OR ALTER TRIGGER dbo.TR_Orders_SignedDelivery ON dbo.Orders
        AFTER UPDATE AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.DeliveryReceipts r ON r.OrderId=i.OrderID
                WHERE r.Status='Signed' AND i.OrderStatus<>'delivered')
                THROW 51003, 'An order with signed delivery evidence must remain delivered.', 1;
        END
        """;
    public const string ReceiptTrigger = """
        CREATE OR ALTER TRIGGER dbo.TR_DeliveryReceipts_Immutable ON dbo.DeliveryReceipts
        AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS(SELECT 1 FROM deleted WHERE Status='Signed')
                THROW 51001, 'Signed delivery evidence is immutable.', 1;
        END
        """;
    public const string AuditTrigger = """
        CREATE OR ALTER TRIGGER dbo.TR_DeliveryAuditLogs_AppendOnly ON dbo.DeliveryAuditLogs
        AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS(SELECT 1 FROM deleted)
                THROW 51002, 'Delivery audit records are append-only.', 1;
        END
        """;
}
