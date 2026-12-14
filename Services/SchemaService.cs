using System.Text;
using Bogus;
using Microsoft.Data.SqlClient;

namespace DbUltra.Services;

/// <summary>1カラム分の定義情報</summary>
public record ColumnInfo(
    string ColumnName,
    string DataType,
    bool IsNullable,
    string? DefaultValue,
    bool IsPrimaryKey,
    string? ForeignKeyRef,
    string? LogicalName,
    string? Remarks,
    List<string> CheckConstraints);

/// <summary>1テーブル分の定義（テーブル名＋カラム一覧）</summary>
public record TableInfo(string TableName, string? LogicalName, List<ColumnInfo> Columns);

/// <summary>生成したデモデータ（挿入対象の列名＋各行の値）。値は型付きのまま保持。</summary>
public record DemoData(List<string> Columns, List<List<object?>> Rows);

/// <summary>デモデータ登録の結果（登録前後の件数＋DBに実際に登録された行）。</summary>
public record DemoInsertResult(int CountBefore, int CountAfter, DemoData InsertedRows);

/// <summary>INSERT対象になる1カラムのメタ情報（IDENTITY列は除外して使う）。</summary>
public record DemoColumnMeta(
    string Name, string TypeName, int MaxLength, int Precision, int Scale,
    bool IsNullable, string? FkTable, string? FkColumn, string? DefaultDefinition);

/// <summary>SQL Server のスキーマ情報を取得する担当クラス。</summary>
public class SchemaService
{
    private readonly IConfiguration _configuration;
    private readonly DbSelection _selection;

    public SchemaService(IConfiguration configuration, DbSelection selection)
    {
        _configuration = configuration;
        _selection = selection;
    }

    /// <summary>今選ばれているデータベース名。</summary>
    public string CurrentDatabase => _selection.Current;

    // 今選ばれているDBの接続文字列を、appsettings.json の ConnectionStrings から受け取る
    // （ConnectionStrings には、DBの名前と同じ名前で、DBごとに接続文字列を書いてある）
    private string ConnectionString =>
        _configuration.GetConnectionString(_selection.Current)
        ?? throw new InvalidOperationException($"接続文字列 '{_selection.Current}' が見つかりません。appsettings.json を確認してください。");

    // 各テーブルの全カラムを、型・NULL可否・既定値・主キー(PK)・外部キー(FK)情報つきで取得する。
    private const string TablesSql = @"
SELECT
    t.name                                            AS TableName,
    c.column_id                                       AS ColumnId,
    c.name                                            AS ColumnName,
    ty.name                                           AS TypeName,
    c.max_length                                      AS MaxLength,
    c.precision                                       AS [Precision],
    c.scale                                           AS Scale,
    c.is_nullable                                     AS IsNullable,
    dc.definition                                     AS DefaultDefinition,
    CASE WHEN pk.column_id IS NOT NULL THEN 1 ELSE 0 END AS IsPrimaryKey,
    fk.ReferencedTable                                AS FkRefTable,
    fk.ReferencedColumn                               AS FkRefColumn,
    CAST(tep.value AS nvarchar(4000))                 AS TableLogicalName,
    CAST(cep.value AS nvarchar(4000))                 AS ColumnLogicalName,
    CAST(rep.value AS nvarchar(4000))                 AS ColumnRemarks
FROM sys.tables t
JOIN sys.columns c       ON c.object_id = t.object_id
JOIN sys.types ty        ON ty.user_type_id = c.user_type_id
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
-- 論理名（拡張プロパティ MS_Description）。minor_id = 0 がテーブル、カラムIDがカラム
LEFT JOIN sys.extended_properties tep
       ON tep.class = 1 AND tep.major_id = t.object_id AND tep.minor_id = 0 AND tep.name = N'MS_Description'
LEFT JOIN sys.extended_properties cep
       ON cep.class = 1 AND cep.major_id = c.object_id AND cep.minor_id = c.column_id AND cep.name = N'MS_Description'
-- 備考（拡張プロパティ Remarks）
LEFT JOIN sys.extended_properties rep
       ON rep.class = 1 AND rep.major_id = c.object_id AND rep.minor_id = c.column_id AND rep.name = N'Remarks'
LEFT JOIN (
    SELECT ic.object_id, ic.column_id
    FROM sys.indexes i
    JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    WHERE i.is_primary_key = 1
) pk ON pk.object_id = c.object_id AND pk.column_id = c.column_id
LEFT JOIN (
    SELECT
        fkc.parent_object_id,
        fkc.parent_column_id,
        rt.name AS ReferencedTable,
        rc.name AS ReferencedColumn
    FROM sys.foreign_key_columns fkc
    JOIN sys.tables  rt ON rt.object_id = fkc.referenced_object_id
    JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
) fk ON fk.parent_object_id = c.object_id AND fk.parent_column_id = c.column_id
ORDER BY t.name, c.column_id;";

    // カラム単位のCHECK制約（parent_column_id が 0 のテーブル単位のものは対象外）
    private const string CheckConstraintsSql = @"
SELECT t.name AS TableName, c.name AS ColumnName, ck.definition
FROM sys.check_constraints ck
JOIN sys.tables  t ON t.object_id = ck.parent_object_id
JOIN sys.columns c ON c.object_id = ck.parent_object_id AND c.column_id = ck.parent_column_id
ORDER BY t.name, c.column_id, ck.name;";

    public async Task<List<TableInfo>> GetTablesAsync()
    {
        var tablesByName = new Dictionary<string, TableInfo>();
        var order = new List<string>();

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(TablesSql, conn);
        // TablesSql の結果を1行ずつ読む（{ } を抜けると reader が自動で閉じる。次の SQL を同じ接続で流すため）
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                var tableName = reader.GetString(reader.GetOrdinal("TableName"));
                TableInfo table;
                if (tablesByName.ContainsKey(tableName))
                {
                    table = tablesByName[tableName];
                }
                else
                {
                    int tableLogicalOrd = reader.GetOrdinal("TableLogicalName");
                    string? tableLogicalName = reader.IsDBNull(tableLogicalOrd) ? null : reader.GetString(tableLogicalOrd);
                    table = new TableInfo(tableName, tableLogicalName, new List<ColumnInfo>());
                    tablesByName[tableName] = table;
                    order.Add(tableName);
                }

                var typeName = reader.GetString(reader.GetOrdinal("TypeName"));
                var maxLength = reader.GetInt16(reader.GetOrdinal("MaxLength"));
                var precision = reader.GetByte(reader.GetOrdinal("Precision"));
                var scale = reader.GetByte(reader.GetOrdinal("Scale"));

                int defOrd = reader.GetOrdinal("DefaultDefinition");
                string? defaultValue = reader.IsDBNull(defOrd) ? null : StripOuterParentheses(reader.GetString(defOrd));

                int fkTableOrd = reader.GetOrdinal("FkRefTable");
                string? fkRef = null;
                if (!reader.IsDBNull(fkTableOrd))
                {
                    var fkTable = reader.GetString(fkTableOrd);
                    var fkColumn = reader.GetString(reader.GetOrdinal("FkRefColumn"));
                    fkRef = $"{fkTable}.{fkColumn}";
                }

                table.Columns.Add(new ColumnInfo(
                    ColumnName: reader.GetString(reader.GetOrdinal("ColumnName")),
                    DataType: FormatType(typeName, maxLength, precision, scale),
                    IsNullable: reader.GetBoolean(reader.GetOrdinal("IsNullable")),
                    DefaultValue: defaultValue,
                    IsPrimaryKey: reader.GetInt32(reader.GetOrdinal("IsPrimaryKey")) == 1,
                    ForeignKeyRef: fkRef,
                    LogicalName: reader.IsDBNull(reader.GetOrdinal("ColumnLogicalName"))
                        ? null
                        : reader.GetString(reader.GetOrdinal("ColumnLogicalName")),
                    Remarks: reader.IsDBNull(reader.GetOrdinal("ColumnRemarks"))
                        ? null
                        : reader.GetString(reader.GetOrdinal("ColumnRemarks")),
                    CheckConstraints: new List<string>()));
            }
        }

        // CHECK制約を読んで、そのカラムの CheckConstraints に足す
        await using (var checkCmd = new SqlCommand(CheckConstraintsSql, conn))
        await using (var r = await checkCmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
            {
                var tableName = r.GetString(0);
                var columnName = r.GetString(1);
                var definition = StripOuterParentheses(r.GetString(2));
                if (tablesByName.ContainsKey(tableName))
                {
                    var table = tablesByName[tableName];
                    table.Columns.FirstOrDefault(c => c.ColumnName == columnName)?.CheckConstraints.Add(definition);
                }
            }
        }

        return order.Select(name => tablesByName[name]).ToList();
    }

    // テーブル名の一覧を取得する（ドロップダウン等で使用）。
    public async Task<List<string>> GetTableNamesAsync()
    {
        var names = new List<string>();
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT name FROM sys.tables ORDER BY name", conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }
        return names;
    }

    // テーブル定義とFK関係から Mermaid の erDiagram 記法の文字列を生成する。
    public async Task<string> GenerateErDiagramAsync()
    {
        var tables = await GetTablesAsync();
        var sb = new StringBuilder();
        // フローチャート記法で描く。矢印は 親(1側) --> 子(多側) に向く。
        sb.AppendLine("graph LR");

        // 各テーブルをノードとして宣言（FKの無い孤立テーブルも図に出すため）
        foreach (var table in tables)
        {
            sb.AppendLine($"    {table.TableName}");
        }

        // リレーション（FK）: 参照先(親)=1側 --> FKを持つ側(子)=多側。矢印は多側を指す。
        var seen = new HashSet<string>();
        foreach (var table in tables)
        {
            foreach (var col in table.Columns)
            {
                if (col.ForeignKeyRef is null) continue;
                var parent = col.ForeignKeyRef.Split('.')[0];
                var key = $"{parent}->{table.TableName}";
                if (seen.Add(key))
                {
                    sb.AppendLine($"    {parent} --> {table.TableName}");
                }
            }
        }

        return sb.ToString();
    }

    // INSERT対象カラム（IDENTITY列を除く）のメタ情報を取得する。
    public async Task<List<DemoColumnMeta>> GetInsertableColumnsAsync(string tableName)
    {
        var list = new List<DemoColumnMeta>();
        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(InsertableColumnsSql, conn);
        cmd.Parameters.AddWithValue("@table", tableName);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new DemoColumnMeta(
                Name: r.GetString(0),
                TypeName: r.GetString(1),
                MaxLength: r.GetInt16(2),
                Precision: r.GetByte(3),
                Scale: r.GetByte(4),
                IsNullable: r.GetBoolean(5),
                FkTable: r.IsDBNull(7) ? null : r.GetString(7),
                FkColumn: r.IsDBNull(8) ? null : r.GetString(8),
                DefaultDefinition: r.IsDBNull(9) ? null : r.GetString(9)));
        }
        return list;
    }

    // デモデータを生成する（DBには書き込まない＝プレビュー用）。
    public async Task<DemoData> GenerateDemoDataAsync(string tableName, int count)
    {
        var allowed = await GetTableNamesAsync();
        if (!allowed.Contains(tableName))
        {
            throw new ArgumentException($"未知のテーブル名です: {tableName}");
        }

        // 既定値が現在時刻の列（登録日時など）は生成しない。INSERTで省略して、DBに現在時刻を入れさせる
        var allColumns = await GetInsertableColumnsAsync(tableName);
        var metas = new List<DemoColumnMeta>();
        foreach (var column in allColumns)
        {
            if (!IsCurrentTimeDefault(column.DefaultDefinition))
            {
                metas.Add(column);
            }
        }

        // FK列は参照先テーブルの既存値からランダムに選ぶ（整合性維持）
        var fkCandidates = new Dictionary<string, List<object?>>();
        await using (var conn = new SqlConnection(ConnectionString))
        {
            await conn.OpenAsync();
            foreach (var m in metas.Where(m => m.FkTable is not null))
            {
                var values = new List<object?>();
                var sql = $"SELECT DISTINCT {QuoteName(m.FkColumn!)} FROM {QuoteName(m.FkTable!)}";
                await using var cmd = new SqlCommand(sql, conn);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    if (!r.IsDBNull(0)) values.Add(r.GetValue(0));
                }
                if (values.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"参照先テーブル '{m.FkTable}' に行がないため '{tableName}' のデモデータを生成できません。先に '{m.FkTable}' のデータを投入してください。");
                }
                fkCandidates[m.Name] = values;
            }
        }

        var faker = new Faker("ja");
        var columns = metas.Select(m => m.Name).ToList();
        var rows = new List<List<object?>>();
        for (int i = 0; i < count; i++)
        {
            var row = new List<object?>(metas.Count);
            // 1行につき1人を決めておき、名前とメールアドレスをその人に合わせる
            var person = SamplePerson.Pick(faker);
            foreach (var m in metas)
            {
                row.Add(m.FkTable is not null
                    ? faker.PickRandom(fkCandidates[m.Name])
                    : GenerateValue(faker, m, person));
            }
            rows.Add(row);
        }
        return new DemoData(columns, rows);
    }

    // 生成済みデモデータをトランザクションで一括INSERTする。
    // 登録前後の件数と、DBに実際に登録された行（IDENTITYや既定値も含む）を返す。
    public async Task<DemoInsertResult> InsertDemoDataAsync(string tableName, List<string> columns, List<List<object?>> rows)
    {
        var allowed = await GetTableNamesAsync();
        if (!allowed.Contains(tableName))
        {
            throw new ArgumentException($"未知のテーブル名です: {tableName}");
        }
        var validColumns = (await GetInsertableColumnsAsync(tableName)).Select(m => m.Name).ToHashSet();
        foreach (var c in columns)
        {
            if (!validColumns.Contains(c))
            {
                throw new ArgumentException($"不正なカラム名です: {c}");
            }
        }

        var countSql = $"SELECT COUNT(*) FROM {QuoteName(tableName)}";

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();

        int countBefore;
        var insertedColumns = new List<string>();
        var insertedRows = new List<List<object?>>();

        await using (var tx = (SqlTransaction)await conn.BeginTransactionAsync())
        {
            try
            {
                // 登録前の件数
                await using (var countCmd = new SqlCommand(countSql, conn, tx))
                {
                    countBefore = (int)(await countCmd.ExecuteScalarAsync())!;
                }

                // OUTPUT INSERTED.* で、DBに実際に登録された行（IDENTITY・既定値を含む）を受け取る
                var colList = JoinQuoted(columns);
                var paramNames = Enumerable.Range(0, columns.Count).Select(i => "@p" + i).ToList();
                var sql = $"INSERT INTO {QuoteName(tableName)} ({colList}) OUTPUT INSERTED.* VALUES ({string.Join(", ", paramNames)})";

                foreach (var row in rows)
                {
                    await using var cmd = new SqlCommand(sql, conn, tx);
                    for (int i = 0; i < columns.Count; i++)
                    {
                        cmd.Parameters.AddWithValue(paramNames[i], row[i] ?? (object)DBNull.Value);
                    }
                    await using var r = await cmd.ExecuteReaderAsync();
                    if (insertedColumns.Count == 0)
                    {
                        for (int i = 0; i < r.FieldCount; i++) insertedColumns.Add(r.GetName(i));
                    }
                    while (await r.ReadAsync())
                    {
                        var values = new List<object?>(r.FieldCount);
                        for (int i = 0; i < r.FieldCount; i++)
                        {
                            values.Add(r.IsDBNull(i) ? null : r.GetValue(i));
                        }
                        insertedRows.Add(values);
                    }
                }
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        // 登録後の件数（コミット後に数え直す）
        int countAfter;
        await using (var countCmd = new SqlCommand(countSql, conn))
        {
            countAfter = (int)(await countCmd.ExecuteScalarAsync())!;
        }

        return new DemoInsertResult(countBefore, countAfter, new DemoData(insertedColumns, insertedRows));
    }

    // ===== CSV取り込み（本テーブル専用） =====
    // CSVの形（見出しなし・1行目からデータ）：0＝書名(Title)、1＝著者(Author)、2＝出版年(PublishedYear)
    public const string BooksTable = "Books";
    private static readonly string[] BooksCsvColumns = { "Title", "Author", "PublishedYear" };

    // 今のDBに本テーブル（Books）があるか。ないDBでは「CSVから読む」を使えないようにする
    public async Task<bool> HasBooksTableAsync()
        => (await GetTableNamesAsync()).Contains(BooksTable);

    // CSVを読んでプレビュー用のデータにする（DBには書き込まない）。
    // 1行でもおかしな行があれば、何行目かを示すエラーにして、何も返さない（＝登録させない）。
    public async Task<DemoData> ReadBooksCsvAsync(string path)
    {
        if (!await HasBooksTableAsync())
        {
            throw new InvalidOperationException($"このデータベース（{CurrentDatabase}）には本テーブル（{BooksTable}）がないため、CSVからは読めません。");
        }

        var linuxPath = ToLinuxPath(path);
        if (!File.Exists(linuxPath))
        {
            throw new FileNotFoundException($"ファイルが見つかりません: {linuxPath}");
        }

        // UTF-8 で読む（BOMがあってもなくてもよい）
        var lines = await File.ReadAllLinesAsync(linuxPath, Encoding.UTF8);
        var rows = new List<List<object?>>();
        for (int i = 0; i < lines.Length; i++)
        {
            int lineNo = i + 1;
            if (string.IsNullOrWhiteSpace(lines[i])) continue;   // 空の行は飛ばす

            var values = lines[i].Split(',').Select(v => v.Trim()).ToArray();
            if (values.Length != BooksCsvColumns.Length)
            {
                throw new FormatException($"{lineNo}行目：値が{values.Length}個あります。書名・著者・出版年の3つにしてください。");
            }
            if (!int.TryParse(values[2], out var year))
            {
                throw new FormatException($"{lineNo}行目：出版年「{values[2]}」を数値に変換できません。");
            }
            rows.Add(new List<object?> { values[0], values[1], year });
        }

        if (rows.Count == 0)
        {
            throw new FormatException("CSVに登録できる行がありません。");
        }
        return new DemoData(BooksCsvColumns.ToList(), rows);
    }

    // CSVから読んだデータを、SqlBulkCopy で本テーブルに一括登録する。
    // 登録前後の件数と、DBに実際に登録された行を返す（デモデータ登録と同じ形）。
    public async Task<DemoInsertResult> BulkInsertBooksAsync(DemoData data)
    {
        if (!await HasBooksTableAsync())
        {
            throw new InvalidOperationException($"このデータベース（{CurrentDatabase}）には本テーブル（{BooksTable}）がありません。");
        }

        // C#の表（DataTable）に、型を付けて詰める
        var table = new System.Data.DataTable();
        table.Columns.Add("Title", typeof(string));
        table.Columns.Add("Author", typeof(string));
        table.Columns.Add("PublishedYear", typeof(int));
        foreach (var row in data.Rows)
        {
            table.Rows.Add(row[0], row[1], row[2]);
        }

        var countSql = $"SELECT COUNT(*) FROM {QuoteName(BooksTable)}";

        await using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();

        int countBefore;
        var insertedColumns = new List<string>();
        var insertedRows = new List<List<object?>>();

        await using (var tx = (SqlTransaction)await conn.BeginTransactionAsync())
        {
            try
            {
                // 登録前の件数と、登録前の最大のBookId（自動採番は増える一方なので、これより大きいものが今回の分）
                await using (var cmd = new SqlCommand(countSql, conn, tx))
                {
                    countBefore = (int)(await cmd.ExecuteScalarAsync())!;
                }
                int maxIdBefore;
                await using (var cmd = new SqlCommand($"SELECT ISNULL(MAX(BookId), 0) FROM {QuoteName(BooksTable)}", conn, tx))
                {
                    maxIdBefore = (int)(await cmd.ExecuteScalarAsync())!;
                }

                // SqlBulkCopy は既定ではCHECK制約とトリガーを無視するので、オプションで効かせる
                var options = SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers;
                using (var bulk = new SqlBulkCopy(conn, options, tx))
                {
                    bulk.DestinationTableName = QuoteName(BooksTable);
                    // BookId は自動採番なので紐付けない
                    bulk.ColumnMappings.Add("Title", "Title");
                    bulk.ColumnMappings.Add("Author", "Author");
                    bulk.ColumnMappings.Add("PublishedYear", "PublishedYear");
                    await bulk.WriteToServerAsync(table);
                }

                // SqlBulkCopy は登録した行を返さないので、同じトランザクションの中で読み直す
                await using (var cmd = new SqlCommand(
                    $"SELECT * FROM {QuoteName(BooksTable)} WHERE BookId > @maxId ORDER BY BookId", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@maxId", maxIdBefore);
                    await using var r = await cmd.ExecuteReaderAsync();
                    for (int i = 0; i < r.FieldCount; i++) insertedColumns.Add(r.GetName(i));
                    while (await r.ReadAsync())
                    {
                        var values = new List<object?>(r.FieldCount);
                        for (int i = 0; i < r.FieldCount; i++)
                        {
                            values.Add(r.IsDBNull(i) ? null : r.GetValue(i));
                        }
                        insertedRows.Add(values);
                    }
                }

                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        // 登録後の件数（コミット後に数え直す）
        int countAfter;
        await using (var cmd = new SqlCommand(countSql, conn))
        {
            countAfter = (int)(await cmd.ExecuteScalarAsync())!;
        }

        return new DemoInsertResult(countBefore, countAfter, new DemoData(insertedColumns, insertedRows));
    }

    // Windows のパス（C:\Users\...）を WSL から読めるパス（/mnt/c/Users/...）に読み替える。
    // それ以外（/home/... など）はそのまま返す。前後の空白と、パスを囲む " は取り除く。
    public static string ToLinuxPath(string path)
    {
        var p = path.Trim().Trim('"');
        if (p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/'))
        {
            var drive = char.ToLowerInvariant(p[0]);
            return $"/mnt/{drive}/" + p.Substring(3).Replace('\\', '/');
        }
        return p;
    }

    private const string InsertableColumnsSql = @"
SELECT c.name, ty.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity,
       fk.ref_table, fk.ref_col, dc.definition
FROM sys.columns c
JOIN sys.types ty ON ty.user_type_id = c.user_type_id
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
LEFT JOIN (
    SELECT fkc.parent_object_id, fkc.parent_column_id,
           rt.name AS ref_table, rc.name AS ref_col
    FROM sys.foreign_key_columns fkc
    JOIN sys.tables  rt ON rt.object_id = fkc.referenced_object_id
    JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
) fk ON fk.parent_object_id = c.object_id AND fk.parent_column_id = c.column_id
WHERE c.object_id = OBJECT_ID(@table) AND c.is_identity = 0
ORDER BY c.column_id;";

    // 列の型と名前から、それっぽいフェイク値を1つ生成する。
    private static object? GenerateValue(Faker faker, DemoColumnMeta m, SamplePerson person)
    {
        var name = m.Name.ToLowerInvariant();
        switch (m.TypeName)
        {
            case "int":
            case "bigint":
            case "smallint":
            case "tinyint":
                if (name.Contains("status"))
                    return faker.Random.Int(1, 3);   // 1＝保留、2＝発送済み、3＝キャンセル
                if (name.Contains("stock") || name.Contains("qty") || name.Contains("quantity"))
                    return faker.Random.Int(0, 100);
                // 上のどれにも当たらない整数のカラム用（現在の仕様では使われない）
                return faker.Random.Int(1, 1000);

            case "decimal":
            case "numeric":
            case "money":
            case "smallmoney":
            {
                // 列の精度（全体の桁数）と小数点以下の桁数から、入る最大値を求める。
                // 例: DECIMAL(5,2) → 整数部3桁 → 最大 999.99。大きすぎる値にならないよう 10000 を上限にする
                int scale = Math.Min((int)m.Scale, 4);
                int integerDigits = Math.Min(m.Precision - m.Scale, 5);   // 上限10000なので5桁まで見れば足りる（大きい精度で計算があふれないように）
                decimal max = Math.Min(Pow10(integerDigits) - 1m / Pow10(m.Scale), 10000m);
                // 切り捨てで丸める（四捨五入だと最大値を超えることがある）
                return Math.Round(faker.Random.Decimal(0, max), scale, MidpointRounding.ToZero);
            }
            case "float":
            case "real":
                return Math.Round(faker.Random.Double(0, 10000), 2);

            case "bit":
                return faker.Random.Bool();

            case "date":
                return faker.Date.Past(2).Date;
            case "datetime":
            case "datetime2":
            case "smalldatetime":
                return faker.Date.Past(2);

            case "nvarchar":
            case "nchar":
            case "varchar":
            case "char":
            case "text":
            case "ntext":
            {
                string s;
                if (name.Contains("email") || name.Contains("mail")) s = person.Email(faker);
                else if (name.Contains("product")) s = SampleProductName.Make(faker);   // 「name」より先に見る（ProductName に人名が入らないように）
                else if (name.Contains("name")) s = person.FullName;
                else if (name.Contains("status")) s = faker.PickRandom(new[] { "Pending", "Shipped", "Cancelled" });
                else if (name.Contains("phone") || name.Contains("tel")) s = faker.Phone.PhoneNumber();
                else if (name.Contains("address")) s = faker.Address.FullAddress();
                else s = faker.Commerce.ProductName();

                // nchar/nvarchar の max_length はバイト数なので文字数は半分
                int maxChars = m.MaxLength == -1
                    ? int.MaxValue
                    : (m.TypeName.StartsWith("n") ? m.MaxLength / 2 : m.MaxLength);
                return s.Length > maxChars ? s.Substring(0, maxChars) : s;
            }

            default:
                return m.IsNullable ? null : "";
        }
    }

    // デモデータ用の人物。漢字の姓名とローマ字を対にして持ち、メールアドレスを名前から作る。
    private record SamplePerson(string Sei, string Mei, string SeiRomaji, string MeiRomaji)
    {
        private static readonly (string Kanji, string Romaji)[] Seis =
        {
            ("佐藤", "sato"), ("鈴木", "suzuki"), ("高橋", "takahashi"), ("田中", "tanaka"),
            ("伊藤", "ito"), ("渡辺", "watanabe"), ("山本", "yamamoto"), ("中村", "nakamura"),
            ("小林", "kobayashi"), ("加藤", "kato"), ("吉田", "yoshida"), ("山田", "yamada"),
            ("佐々木", "sasaki"), ("山口", "yamaguchi"), ("松本", "matsumoto"), ("井上", "inoue"),
            ("木村", "kimura"), ("林", "hayashi"), ("斎藤", "saito"), ("清水", "shimizu"),
        };

        private static readonly (string Kanji, string Romaji)[] Meis =
        {
            ("蓮", "ren"), ("大翔", "hiroto"), ("湊", "minato"), ("樹", "itsuki"),
            ("翔太", "shota"), ("健太", "kenta"), ("拓海", "takumi"), ("大輔", "daisuke"),
            ("陽菜", "hina"), ("結衣", "yui"), ("莉子", "riko"), ("美咲", "misaki"),
            ("さくら", "sakura"), ("葵", "aoi"), ("花子", "hanako"), ("太郎", "taro"),
        };

        private static readonly string[] Domains = { "gmail.com", "yahoo.com", "hotmail.com" };

        public static SamplePerson Pick(Faker faker)
        {
            var sei = faker.PickRandom(Seis);
            var mei = faker.PickRandom(Meis);
            return new SamplePerson(sei.Kanji, mei.Kanji, sei.Romaji, mei.Romaji);
        }

        public string FullName => $"{Sei} {Mei}";

        // 実在しそうな形のメールアドレス（例: suzuki_123@gmail.com / taro.suzuki@yahoo.com）
        public string Email(Faker faker)
        {
            var local = faker.Random.Int(0, 4) switch
            {
                0 => $"{SeiRomaji}_{faker.Random.Int(1, 999)}",
                1 => $"{MeiRomaji}.{SeiRomaji}",
                2 => $"{SeiRomaji}.{MeiRomaji}{faker.Random.Int(1, 99)}",
                3 => $"{MeiRomaji}_{SeiRomaji}",
                _ => $"{SeiRomaji}{MeiRomaji}{faker.Random.Int(1990, 2005)}",
            };
            return $"{local}@{faker.PickRandom(Domains)}";
        }
    }

    // SQL Server が既定値の定義に付ける外側のカッコを外す（例: ((0)) → 0、(N'Pending') → N'Pending'）。
    // 全体が1組のカッコで囲まれている間だけ外す。文字列リテラル内のカッコは数えない。
    private static string StripOuterParentheses(string definition)
    {
        var s = definition.Trim();
        while (s.Length >= 2 && s[0] == '(' && s[^1] == ')' && ClosingParenIndex(s) == s.Length - 1)
        {
            s = s[1..^1].Trim();
        }
        return s;
    }

    // 先頭の '(' に対応する ')' の位置を返す（見つからなければ -1）。
    private static int ClosingParenIndex(string s)
    {
        int depth = 0;
        bool inQuote = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\'') { inQuote = !inQuote; continue; }
            if (inQuote) continue;
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return i;
        }
        return -1;
    }

    // 既定値が現在時刻を入れる関数かどうか（例: (sysutcdatetime()) や (CONVERT(datetime2, sysdatetimeoffset() AT TIME ZONE ...))）
    private static bool IsCurrentTimeDefault(string? definition)
    {
        if (definition is null) return false;
        var d = definition.ToLowerInvariant();
        return d.Contains("getdate()") || d.Contains("getutcdate()") || d.Contains("sysdatetime()")
            || d.Contains("sysutcdatetime()") || d.Contains("sysdatetimeoffset()") || d.Contains("current_timestamp");
    }

    // デモデータ用の商品名。実在しない、それらしい商品名を言葉の組み合わせで作る
    private static class SampleProductName
    {
        private static readonly string[] Features =
        {
            "ワイヤレス", "コンパクト", "折りたたみ", "防水", "高速", "軽量", "静音", "大容量",
        };

        private static readonly string[] Items =
        {
            "マウス", "キーボード", "イヤホン", "USB-Cケーブル", "ノートPC", "モニター", "スピーカー", "充電器",
            "リュック", "デスクライト", "モバイルバッテリー", "Webカメラ",
        };

        public static string Make(Faker faker) => faker.PickRandom(Features) + faker.PickRandom(Items);
    }

    // 10 の n 乗（decimal）
    private static decimal Pow10(int n)
    {
        decimal result = 1m;
        for (int i = 0; i < n; i++) result *= 10m;
        return result;
    }

    private static string JoinQuoted(IEnumerable<string> names)
        => string.Join(", ", names.Select(QuoteName));

    // 識別子を [ ] で囲む。内部の ] は ]] にエスケープ。
    private static string QuoteName(string identifier)
        => "[" + identifier.Replace("]", "]]") + "]";

    // sys.types の生の長さ/精度から、人間が読む型表記（例: nvarchar(100), decimal(10,2)）を組み立てる。
    private static string FormatType(string typeName, short maxLength, byte precision, byte scale)
    {
        switch (typeName)
        {
            // Unicode文字列は max_length が「バイト数」なので2で割って文字数にする
            case "nvarchar":
            case "nchar":
                return maxLength == -1 ? $"{typeName}(max)" : $"{typeName}({maxLength / 2})";
            case "varchar":
            case "char":
            case "varbinary":
            case "binary":
                return maxLength == -1 ? $"{typeName}(max)" : $"{typeName}({maxLength})";
            case "decimal":
            case "numeric":
                return $"{typeName}({precision},{scale})";
            default:
                return typeName;
        }
    }
}
