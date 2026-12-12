-- DbUltra 練習用サンプルDB & テーブル作成スクリプト
-- 実行: docker cp 後に sqlcmd -i で流す（手順は会話参照）
-- テーブル・カラムの論理名は logical-names.sql に分けてある。このスクリプトのあとに続けて流す

IF DB_ID(N'ShoppingDB') IS NULL
    CREATE DATABASE ShoppingDB;
GO

USE ShoppingDB;
GO

-- 既存なら作り直し（FK依存の逆順でDROP）
IF OBJECT_ID(N'dbo.OrderItems', N'U') IS NOT NULL DROP TABLE dbo.OrderItems;
IF OBJECT_ID(N'dbo.Orders',     N'U') IS NOT NULL DROP TABLE dbo.Orders;
IF OBJECT_ID(N'dbo.Products',   N'U') IS NOT NULL DROP TABLE dbo.Products;
IF OBJECT_ID(N'dbo.Customers',  N'U') IS NOT NULL DROP TABLE dbo.Customers;
GO

CREATE TABLE dbo.Customers (
    CustomerId  INT           IDENTITY(1,1) NOT NULL,
    Name        NVARCHAR(100) NOT NULL,
    Email       NVARCHAR(255) NULL,
    CreatedAt   DATETIME2     NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT CONVERT(DATETIME2, SYSDATETIMEOFFSET() AT TIME ZONE 'Tokyo Standard Time'),  -- 日本時間
    CONSTRAINT PK_Customers PRIMARY KEY (CustomerId)
);
GO

CREATE TABLE dbo.Products (
    ProductId   INT            IDENTITY(1,1) NOT NULL,
    ProductName NVARCHAR(100)  NOT NULL,
    UnitPrice   DECIMAL(10,2)  NOT NULL,
    Stock       INT            NOT NULL CONSTRAINT DF_Products_Stock DEFAULT 0,
    CONSTRAINT PK_Products PRIMARY KEY (ProductId)
);
GO

CREATE TABLE dbo.Orders (
    OrderId     INT          IDENTITY(1,1) NOT NULL,
    CustomerId  INT          NOT NULL,
    OrderDate   DATE         NOT NULL,
    Status      INT          NOT NULL CONSTRAINT DF_Orders_Status DEFAULT 1,  -- 1＝保留、2＝発送済み、3＝キャンセル
                                         CONSTRAINT CK_Orders_Status CHECK (Status BETWEEN 1 AND 3),
    CONSTRAINT PK_Orders PRIMARY KEY (OrderId),
    CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId) REFERENCES dbo.Customers(CustomerId)
);
GO

CREATE TABLE dbo.OrderItems (
    OrderItemId INT IDENTITY(1,1) NOT NULL,
    OrderId     INT NOT NULL,
    ProductId   INT NOT NULL,
    Quantity    INT NOT NULL,
    CONSTRAINT PK_OrderItems PRIMARY KEY (OrderItemId),
    CONSTRAINT FK_OrderItems_Orders   FOREIGN KEY (OrderId)   REFERENCES dbo.Orders(OrderId),
    CONSTRAINT FK_OrderItems_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(ProductId)
);
GO

-- サンプルデータ
INSERT INTO dbo.Customers (Name, Email) VALUES
 (N'山田太郎', N'yamada@example.com'),
 (N'佐藤花子', N'sato@example.com'),
 (N'鈴木一郎', NULL);
GO

INSERT INTO dbo.Products (ProductName, UnitPrice, Stock) VALUES
 (N'ノートPC',         98000.00, 10),
 (N'ワイヤレスマウス',  2980.00, 50),
 (N'USB-Cケーブル',      880.00, 200);
GO

INSERT INTO dbo.Orders (CustomerId, OrderDate, Status) VALUES
 (1, '2026-06-01', 2),
 (1, '2026-06-05', 1),
 (2, '2026-06-08', 2);
GO

INSERT INTO dbo.OrderItems (OrderId, ProductId, Quantity) VALUES
 (1, 1, 1),
 (1, 2, 2),
 (2, 3, 5),
 (3, 2, 1);
GO
