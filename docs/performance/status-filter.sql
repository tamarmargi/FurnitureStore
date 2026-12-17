SET NOCOUNT ON;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
DECLARE @s nvarchar(4000) = N'["Paid","InProduction","ReadyForDelivery","DeliveryScheduled"]';
PRINT '--- A: OPENJSON';
SELECT [o].[Id], [o].[CreatedAt], [o].[FirstName], CASE WHEN EXISTS (SELECT 1 FROM [PaymentTransactions] AS [p] WHERE [o].[Id] = [p].[OrderId] AND [p].[AttentionReason] <> N'None' AND [p].[ResolvedAt] IS NULL) THEN 1 ELSE 0 END
FROM [Orders] AS [o]
WHERE [o].[Status] IN (SELECT [f].[value] FROM OPENJSON(@s) WITH ([value] nvarchar(30) '$') AS [f])
ORDER BY [o].[CreatedAt] DESC, [o].[Id] DESC OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY;
PRINT '--- B: constants';
SELECT [o].[Id], [o].[CreatedAt], [o].[FirstName], CASE WHEN EXISTS (SELECT 1 FROM [PaymentTransactions] AS [p] WHERE [o].[Id] = [p].[OrderId] AND [p].[AttentionReason] <> N'None' AND [p].[ResolvedAt] IS NULL) THEN 1 ELSE 0 END
FROM [Orders] AS [o]
WHERE [o].[Status] IN (N'Paid', N'InProduction', N'ReadyForDelivery', N'DeliveryScheduled')
ORDER BY [o].[CreatedAt] DESC, [o].[Id] DESC OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY;
PRINT '--- C: name search constants';
SELECT TOP 25 [o].[Id] FROM [Orders] AS [o]
WHERE [o].[Status] IN (N'Paid', N'InProduction', N'ReadyForDelivery', N'DeliveryScheduled', N'Delivered', N'Cancelled', N'Returned', N'PendingPayment')
AND ([o].[FirstName] LIKE N'כהן%' OR [o].[LastName] LIKE N'כהן%')
ORDER BY [o].[CreatedAt] DESC, [o].[Id] DESC;
