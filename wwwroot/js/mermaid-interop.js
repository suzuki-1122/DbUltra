// Mermaid の初期化（自動描画はオフ。Blazorから明示的に描画する）
mermaid.initialize({ startOnLoad: false, securityLevel: 'loose' });

window.dbultraMermaid = {
    // 指定要素に、Mermaid定義テキストから生成したSVGを描画する
    render: async function (containerId, definition) {
        const el = document.getElementById(containerId);
        if (!el) return;
        try {
            const id = 'mmd-' + Date.now();
            const { svg } = await mermaid.render(id, definition);
            el.innerHTML = svg;
        } catch (e) {
            const msg = (e && e.message) ? e.message : String(e);
            el.innerHTML = '<pre style="color:#b00;white-space:pre-wrap">' + msg + '</pre>';
        }
    }
};
