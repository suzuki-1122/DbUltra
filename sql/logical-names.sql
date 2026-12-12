-- DbUltra 練習用DB：テーブル・カラムの論理名と備考を登録するスクリプト
-- 論理名は SQL Server の拡張プロパティ（MS_Description）、備考は拡張プロパティ（Remarks）に入れる。
-- 何度流してもよい（あれば更新、なければ追加）。seed-demo.sql のあとに流す。

USE ShoppingDB;
GO

IF OBJECT_ID(N'dbo.SetLogicalName', N'P') IS NOT NULL DROP PROCEDURE dbo.SetLogicalName;
GO

-- @column を NULL にするとテーブル、指定するとカラムに登録する。
-- @property は既定で MS_Description（論理名）。備考は N'Remarks' を指定する
CREATE PROCEDURE dbo.SetLogicalName
    @table    SYSNAME,
    @column   SYSNAME = NULL,
    @name     NVARCHAR(200),
    @property SYSNAME = N'MS_Description'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @level2type VARCHAR(128) = CASE WHEN @column IS NULL THEN NULL ELSE 'COLUMN' END;

    IF EXISTS (
        SELECT 1
        FROM sys.extended_properties ep
        WHERE ep.class = 1
          AND ep.name = @property
          AND ep.major_id = OBJECT_ID(N'dbo.' + @table)
          AND ep.minor_id = ISNULL(COLUMNPROPERTY(OBJECT_ID(N'dbo.' + @table), @column, 'ColumnId'), 0)
    )
        EXEC sys.sp_updateextendedproperty
            @name = @property, @value = @name,
            @level0type = 'SCHEMA', @level0name = 'dbo',
            @level1type = 'TABLE',  @level1name = @table,
            @level2type = @level2type, @level2name = @column;
    ELSE
        EXEC sys.sp_addextendedproperty
            @name = @property, @value = @name,
            @level0type = 'SCHEMA', @level0name = 'dbo',
            @level1type = 'TABLE',  @level1name = @table,
            @level2type = @level2type, @level2name = @column;
END
GO

-- Customers
EXEC dbo.SetLogicalName @table = N'Customers', @name = N'顧客';
EXEC dbo.SetLogicalName @table = N'Customers', @column = N'CustomerId', @name = N'顧客ID';
EXEC dbo.SetLogicalName @table = N'Customers', @column = N'Name',       @name = N'氏名';
EXEC dbo.SetLogicalName @table = N'Customers', @column = N'Email',      @name = N'メールアドレス';
EXEC dbo.SetLogicalName @table = N'Customers', @column = N'CreatedAt',  @name = N'登録日時';

-- Products
EXEC dbo.SetLogicalName @table = N'Products', @name = N'商品';
EXEC dbo.SetLogicalName @table = N'Products', @column = N'ProductId',   @name = N'商品ID';
EXEC dbo.SetLogicalName @table = N'Products', @column = N'ProductName', @name = N'商品名';
EXEC dbo.SetLogicalName @table = N'Products', @column = N'UnitPrice',   @name = N'単価';
EXEC dbo.SetLogicalName @table = N'Products', @column = N'Stock',       @name = N'在庫数';

-- Orders
EXEC dbo.SetLogicalName @table = N'Orders', @name = N'注文';
EXEC dbo.SetLogicalName @table = N'Orders', @column = N'OrderId',    @name = N'注文ID';
EXEC dbo.SetLogicalName @table = N'Orders', @column = N'CustomerId', @name = N'顧客ID';
EXEC dbo.SetLogicalName @table = N'Orders', @column = N'OrderDate',  @name = N'注文日';
EXEC dbo.SetLogicalName @table = N'Orders', @column = N'Status',     @name = N'ステータス';
EXEC dbo.SetLogicalName @table = N'Orders', @column = N'Status',     @name = N'1＝保留、2＝発送済み、3＝キャンセル', @property = N'Remarks';

-- OrderItems
EXEC dbo.SetLogicalName @table = N'OrderItems', @name = N'注文明細';
EXEC dbo.SetLogicalName @table = N'OrderItems', @column = N'OrderItemId', @name = N'注文明細ID';
EXEC dbo.SetLogicalName @table = N'OrderItems', @column = N'OrderId',     @name = N'注文ID';
EXEC dbo.SetLogicalName @table = N'OrderItems', @column = N'ProductId',   @name = N'商品ID';
EXEC dbo.SetLogicalName @table = N'OrderItems', @column = N'Quantity',    @name = N'数量';
GO

-- 登録用の手続きは使い終わったら消す（テーブル一覧などに残さないため）
DROP PROCEDURE dbo.SetLogicalName;
GO
