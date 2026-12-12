namespace DbUltra.Services;

/// <summary>
/// 今どのデータベースを見ているかを持つクラス。
/// Scoped で登録するので、ブラウザの接続（Blazor の回線）ごとに1つ。
/// ページを再読み込みすると回線が作り直されるので、最初のDBに戻る。
/// </summary>
public class DbSelection
{
    /// <summary>選べるデータベースの一覧（appsettings.json の "Databases"）。</summary>
    public IReadOnlyList<string> Available { get; }

    /// <summary>今選ばれているデータベース名。</summary>
    public string Current { get; private set; }

    /// <summary>選ばれているデータベースが変わったときに呼ばれる。画面はこれを受けて表示を読み直す。</summary>
    public event Action? Changed;

    public DbSelection(IConfiguration configuration)
    {
        Available = configuration.GetSection("Databases").Get<string[]>() ?? Array.Empty<string>();
        if (Available.Count == 0)
        {
            throw new InvalidOperationException("appsettings.json の \"Databases\" に、選べるデータベース名がありません。");
        }
        Current = Available[0];
    }

    /// <summary>データベースを切り替える。一覧にない名前は受け付けない。</summary>
    public void Select(string databaseName)
    {
        if (!Available.Contains(databaseName))
        {
            throw new ArgumentException($"選べないデータベースです: {databaseName}");
        }
        if (Current == databaseName) return;
        Current = databaseName;
        Changed?.Invoke();
    }
}
