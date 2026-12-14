# DbUltra

SQL Server のデータベースにつないで、テーブル定義と ER図を表示し、デモデータを登録できる Web アプリです。

## 作ったきっかけ

単体テスト用のデータを作ったとき、型の長さや精度に収まるように、主キーが重複しないようにと考えながら値を用意するのが手間でした。これを自動でできるようにしたいと思い、デモデータ生成の機能を作りました。

テーブル定義の画面は、業務でテーブル定義を確認できるツールをよく使っていて、便利だったので作りました。

## 開発の進め方

どんな機能にするか、どう動かすかといった仕様は自分で決め、コードは AI（Claude Code）に書かせました。できあがったコードはすべて読み、処理の内容を理解しています。

## 機能

つなぐデータベースは、左メニューで切り替えます。

| 機能 | 内容 |
|---|---|
| テーブル定義 | テーブルごとに、カラムの物理名・論理名・型・NULL・既定値・制約（PK・FK・CHECK）・備考を表示する |
| ER図 | テーブルと外部キーの関係を図で表示する |
| デモデータ生成（ShoppingDB） | テーブルと件数を選ぶと、型の長さや精度に合わせた値を作る。外部キーのカラムには、参照先のテーブルにある値を使う |
| CSV 取り込み（LibraryDB） | CSV を読み込み、SqlBulkCopy で一括登録する |

デモデータと CSV は、どちらもプレビューで内容を確認してから登録します。登録はトランザクションの中で行い、途中でエラーになったら1件も登録しません。

## 使用技術

- C# / .NET 8 / ASP.NET Core Blazor Web App
- SQL Server 2022（Docker）
- Microsoft.Data.SqlClient（データベースへの接続）
- Bogus（デモデータの値の生成）
- Mermaid（ER図の描画）

## 練習用のデータベース

| データベース | テーブル | 用途 |
|---|---|---|
| ShoppingDB | Customers、Products、Orders、OrderItems | テーブル定義、ER図、デモデータ生成 |
| LibraryDB | Books | データベースの切り替え、CSV 取り込み |

LibraryDB は、データベースの切り替えと CSV 取り込みを確かめるための最小構成です。著者や出版社はマスターテーブルに分けられますが、この目的には必要ないので省略しました。

## CSV の形式

- 文字コードは UTF-8、見出し行はなし
- 1行に「書名,著者,出版年」の3つ

```
夜明けの図書室,鈴木 太郎,2018
```

形式に合わない行が1行でもあると、何行目かを表示して、登録には進みません。試すときは [sample-data/books.csv](sample-data/books.csv) を使えます。`C:\` で始まる Windows のパスは、WSL から読めるように `/mnt/c/` に読み替えます。

## 動かし方

.NET 8 SDK と Docker が必要です。コマンドは、このリポジトリのフォルダで実行します。`<パスワード>` には、自分で決めたパスワードを入れてください（8文字以上で、英大文字・英小文字・数字・記号のうち3種類以上）。

1. SQL Server を起動する

   ```bash
   docker run -d --name dbultra-sqlserver -e "ACCEPT_EULA=Y" -e 'MSSQL_SA_PASSWORD=<パスワード>' -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
   ```

2. 練習用のデータベースを作る（SQL Server の起動が終わるまで、30秒ほど待ってから実行する）

   ```bash
   docker cp sql dbultra-sqlserver:/tmp/
   for f in seed-demo logical-names seed-library; do
     docker exec dbultra-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P '<パスワード>' -C -i /tmp/sql/$f.sql
   done
   ```

3. 接続文字列をユーザーシークレットに登録する（パスワードをリポジトリに含めないため）

   ```bash
   dotnet user-secrets set "ConnectionStrings:ShoppingDB" 'Server=localhost,1433;Database=ShoppingDB;User Id=sa;Password=<パスワード>;TrustServerCertificate=True;'
   dotnet user-secrets set "ConnectionStrings:LibraryDB" 'Server=localhost,1433;Database=LibraryDB;User Id=sa;Password=<パスワード>;TrustServerCertificate=True;'
   ```

4. アプリを起動して、ブラウザで http://localhost:5297 を開く

   ```bash
   dotnet run --launch-profile http
   ```
