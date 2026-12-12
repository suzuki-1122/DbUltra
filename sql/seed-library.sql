-- DbUltra 練習用DB（2つ目）：LibraryDB の作成スクリプト
-- 目的：複数DBの切り替えと、CSV取り込み（SqlBulkCopy）を確かめるための最小構成（テーブル1つ）
-- 実行: docker cp 後に sqlcmd -i で流す。何度流してもよい（本テーブルは作り直す）

IF DB_ID(N'LibraryDB') IS NULL
    CREATE DATABASE LibraryDB;
GO

USE LibraryDB;
GO

IF OBJECT_ID(N'dbo.Books', N'U') IS NOT NULL DROP TABLE dbo.Books;
GO

CREATE TABLE dbo.Books (
    BookId        INT            IDENTITY(1,1) NOT NULL,
    Title         NVARCHAR(200)  NOT NULL,
    Author        NVARCHAR(100)  NOT NULL,
    PublishedYear INT            NOT NULL,
    CONSTRAINT PK_Books PRIMARY KEY (BookId)
);
GO

-- 論理名（拡張プロパティ MS_Description）
EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'本',
     @level0type = 'SCHEMA', @level0name = 'dbo', @level1type = 'TABLE', @level1name = 'Books';
EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'本ID',
     @level0type = 'SCHEMA', @level0name = 'dbo', @level1type = 'TABLE', @level1name = 'Books', @level2type = 'COLUMN', @level2name = 'BookId';
EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'書名',
     @level0type = 'SCHEMA', @level0name = 'dbo', @level1type = 'TABLE', @level1name = 'Books', @level2type = 'COLUMN', @level2name = 'Title';
EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'著者',
     @level0type = 'SCHEMA', @level0name = 'dbo', @level1type = 'TABLE', @level1name = 'Books', @level2type = 'COLUMN', @level2name = 'Author';
EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'出版年',
     @level0type = 'SCHEMA', @level0name = 'dbo', @level1type = 'TABLE', @level1name = 'Books', @level2type = 'COLUMN', @level2name = 'PublishedYear';
GO

-- 初期データは入れない（サンプルデータ生成・CSV取り込みで入れる）
