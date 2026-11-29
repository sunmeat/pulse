using System.Text.Json;

namespace Sunmeat.Pulse;

internal static class HtmlReport
{
    public static async Task Write(StreamWriter writer, IReadOnlyList<PulseEvent> events, PulseExportOptions options, CancellationToken token)
    {
        var words = options.Ukrainian
            ? new[] { "Звіт про події", "Огляд застосунку", "Події", "Рівень", "Усі рівні", "Категорія", "Усі категорії",
                "Пошук у повідомленнях і властивостях", "Від", "До", "Час", "Повідомлення", "Спочатку нові", "Спочатку старі",
                "Експорт JSONL", "Тема", "Часова шкала", "Попередня", "Наступна", "Подій не знайдено", "Властивості", "Виняток", "Режим офлайн" }
            : new[] { "Event report", "Application activity", "Events", "Level", "All levels", "Category", "All categories",
                "Search messages and properties", "From", "To", "Time", "Message", "Newest first", "Oldest first",
                "Export JSONL", "Theme", "Timeline", "Previous", "Next", "No matching events", "Properties", "Exception", "Offline report" };

        await writer.WriteAsync(Head.Replace("{{lang}}", options.Ukrainian ? "uk" : "en", StringComparison.Ordinal)
            .AsMemory(), token).ConfigureAwait(false);
        await writer.WriteAsync(JsonSerializer.Serialize(words).AsMemory(), token).ConfigureAwait(false);
        await writer.WriteAsync("</script>\n<script id=\"events\" type=\"application/json\">[\n".AsMemory(), token).ConfigureAwait(false);
        for (var i = 0; i < events.Count; i++)
        {
            var entry = events[i];
            await writer.WriteLineAsync((PulseEventJson.Serialize(entry) + (i + 1 < events.Count ? "," : "")).AsMemory(), token)
                .ConfigureAwait(false);
        }
        await writer.WriteAsync(Foot.AsMemory(), token).ConfigureAwait(false);
    }

    private const string Head = """
        <!DOCTYPE html>
        <html lang="{{lang}}">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
          <title>Sunmeat.Pulse</title>
          <style>
            :root { color-scheme:dark; --bg:#0b1315; --panel:#111e22; --ink:#e9f5f2; --muted:#adc2c0; --line:#284044; --accent:#53dfb8; --hover:#172b2b }
            :root[data-theme=light] { color-scheme:light; --bg:#eff6f4; --panel:#fff; --ink:#123434; --muted:#466360; --line:#c8dcd8; --accent:#106a56; --hover:#eaf6f1 }
            * { box-sizing:border-box }
            body { margin:0; font:15px/1.6 system-ui,sans-serif; background:var(--bg); color:var(--ink) }
            main { width:min(1280px,100% - 56px); margin:0 auto 50px }
            header { display:flex; align-items:center; justify-content:space-between; min-height:90px; border-bottom:1px solid var(--line); gap:12px }
            .brand { display:flex; align-items:center; gap:12px; font-size:16px; font-weight:750 }
            .brand svg { width:38px; height:28px; color:var(--accent) }
            .actions { display:flex; gap:9px; align-items:center }
            .pill { color:var(--muted); border:1px solid var(--line); border-radius:99px; padding:3px 11px; white-space:nowrap; font-size:12px }
            h1 { font-size:clamp(36px,6vw,64px); margin:2px 0 20px; line-height:1.03; letter-spacing:-.055em }
            h2 { font-size:16px; margin:0; font-weight:700 }
            .kicker { color:var(--accent); margin:28px 0 0; font-size:12px; text-transform:uppercase; letter-spacing:.13em; font-weight:700 }
            .stats { display:grid; grid-template-columns:repeat(auto-fit,minmax(102px,1fr)); gap:10px; margin-bottom:19px }
            .stat, .panel { border:1px solid var(--line); border-radius:13px; background:var(--panel) }
            .stat { padding:11px 14px; color:var(--muted); font-size:12px }
            .stat strong { display:block; font-size:25px; color:var(--ink); line-height:1.3 }
            .panel { padding:16px 19px; margin-bottom:16px }
            .timeline { height:86px; display:flex; gap:5px; align-items:end; padding-top:14px }
            .bar { flex:1; background:var(--accent); opacity:.67; border-radius:3px 3px 0 0; min-height:2px }
            .filters { display:grid; grid-template-columns:minmax(180px,2fr) repeat(5,minmax(95px,1fr)); gap:9px; align-items:end; margin:12px 0 }
            label { color:var(--muted); font-size:12px }
            input, select, button { font:inherit; color:var(--ink); background:var(--bg); border:1px solid var(--line); border-radius:7px; min-height:35px; padding:5px 9px }
            input, select { width:100%; display:block; margin-top:4px }
            button { cursor:pointer; white-space:nowrap }
            button:not(:disabled):hover { border-color:var(--accent) }
            button:disabled { opacity:.45; cursor:default }
            .scroller { overflow:auto }
            table { border-collapse:collapse; width:100%; min-width:530px; table-layout:fixed }
            td, th { text-align:left; padding:9px 10px; border-top:1px solid var(--line); vertical-align:top; overflow-wrap:anywhere }
            th { color:var(--muted); font-size:12px; letter-spacing:.03em }
            th:nth-child(1) { width:154px } th:nth-child(2) { width:88px } th:nth-child(3) { width:140px }
            td:nth-child(1) { font-size:12px; color:var(--muted); font-variant-numeric:tabular-nums }
            td:nth-child(2) { font-size:12px; font-weight:750; text-transform:uppercase; color:var(--accent) }
            td[data-level=Error], td[data-level=Critical] { color:#f7788d }
            td[data-level=Warning] { color:#d4a749 }
            td[data-level=Debug] { color:#a797e6 }
            details { margin-top:5px; color:var(--muted); font-size:12px }
            summary { cursor:pointer }
            pre { background:var(--bg); padding:9px; overflow:auto; white-space:pre-wrap }
            footer { display:flex; align-items:center; justify-content:flex-end; gap:8px; padding-top:12px }
            @media (max-width:850px) { .filters { grid-template-columns:repeat(3,1fr) } }
            @media (max-width:540px) { main { width:calc(100% - 26px) } .filters { grid-template-columns:repeat(2,minmax(0,1fr)) } .pill { display:none } }
          </style>
        </head>
        <body>
          <main>
            <header>
              <div class="brand"><svg viewBox="0 0 48 32" aria-hidden="true"><path d="M1 17h10l5-7 7 18L32 4l5 13h10" fill="none" stroke="currentColor" stroke-width="3.5" stroke-linecap="round" stroke-linejoin="round"/></svg>Sunmeat.Pulse</div>
              <div class="actions"><span id="offline" class="pill"></span><button id="theme"></button><button id="export"></button></div>
            </header>
            <p id="kicker" class="kicker"></p>
            <h1 id="title"></h1>
            <section id="stats" class="stats"></section>
            <section class="panel"><h2 id="timelineTitle"></h2><div class="timeline" id="timeline"></div></section>
            <section class="panel">
              <h2 id="listTitle"></h2>
              <div class="filters">
                <label><span id="searchLabel"></span><input id="query" type="search"></label>
                <label><span id="levelLabel"></span><select id="level"></select></label>
                <label><span id="categoryLabel"></span><select id="category"></select></label>
                <label><span id="fromLabel"></span><input id="from" type="date"></label>
                <label><span id="toLabel"></span><input id="to" type="date"></label>
                <label><span id="timeLabel"></span><select id="sort"></select></label>
              </div>
              <div class="scroller"><table><thead><tr id="columns"></tr></thead><tbody id="rows"></tbody></table></div>
              <footer><span id="count" aria-live="polite"></span><button id="prev"></button><button id="next"></button></footer>
            </section>
          </main>
          <script id="labels" type="application/json">
        """;

    private const string Foot = """
        ]</script>
        <script>
          'use strict';
          const byId = id => document.getElementById(id);
          const t = JSON.parse(byId('labels').textContent);
          const events = JSON.parse(byId('events').textContent);
          document.title = 'Sunmeat.Pulse · ' + t[0];
          const labels = {title:0,kicker:1,listTitle:2,levelLabel:3,categoryLabel:5,searchLabel:7,fromLabel:8,toLabel:9,
            timeLabel:10,export:14,theme:15,timelineTitle:16,prev:17,next:18,offline:22};
          Object.entries(labels).forEach(([id,i]) => byId(id).textContent = t[i]);
          const levels = ['Trace','Debug','Info','Success','Warning','Error','Critical'];
          const categories = [...new Set(events.flatMap(event => event.category ? [event.category] : []))].sort();
          function node(tag, text) {
            const element = document.createElement(tag);
            if (text !== undefined) element.textContent = text;
            return element;
          }
          function option(id, value, label) {
            const element = node('option', label);
            element.value = value;
            byId(id).append(element);
          }
          option('level','',t[4]);
          levels.forEach(level => option('level',level,level));
          option('category','',t[6]);
          categories.forEach(category => option('category',category,category));
          option('sort','desc',t[12]);
          option('sort','asc',t[13]);
          [t[10],t[3],t[5],t[11]].forEach(name => byId('columns').append(node('th',name)));

          const source = events.map(event => ({event, time:Date.parse(event.timestamp), text:JSON.stringify(event).toLocaleLowerCase()}));
          const pageSize = 100;
          let filtered = [];
          let page = 0;

          function draw(reset = false) {
            if (reset) page = 0;
            const q = byId('query').value.toLocaleLowerCase().trim();
            const from = byId('from').value ? Date.parse(byId('from').value + 'T00:00:00Z') : -Infinity;
            const to = byId('to').value ? Date.parse(byId('to').value + 'T00:00:00Z') + 86400000 : Infinity;
            const level = byId('level').value, category = byId('category').value;
            const direction = byId('sort').value === 'asc' ? 1 : -1;
            filtered = source.filter(item => (!q || item.text.includes(q)) &&
              (!level || item.event.level === level) && (!category || item.event.category === category) &&
              item.time >= from && item.time < to).sort((a,b) => direction * (a.time - b.time));

            const counts = new Map(levels.map(level => [level,0]));
            for (const item of filtered) counts.set(item.event.level,(counts.get(item.event.level) || 0) + 1);
            const stats = byId('stats');
            stats.replaceChildren();
            for (const [label,count] of [[t[2],filtered.length],...counts]) {
              const entry = node('div',label);
              entry.className = 'stat';
              entry.append(node('strong',count.toLocaleString()));
              stats.append(entry);
            }
            timeline();
            const rows = byId('rows');
            rows.replaceChildren();
            for (const {event} of filtered.slice(page * pageSize,(page + 1) * pageSize)) {
              const row = node('tr');
              const level = node('td',event.level);
              level.dataset.level = event.level;
              row.append(node('td',new Date(event.timestamp).toLocaleString()),level,node('td',event.category || '—'));
              const message = node('td',event.message);
              if (event.properties && Object.keys(event.properties).length) detail(message,t[20],event.properties);
              if (event.exception) detail(message,t[21],event.exception);
              row.append(message);
              rows.append(row);
            }
            if (!filtered.length) {
              const cell = node('td',t[19]);
              cell.colSpan = 4;
              const row = node('tr');
              row.append(cell);
              rows.append(row);
            }
            byId('count').textContent = (filtered.length ? (page * pageSize + 1) + '–' + Math.min(filtered.length,(page + 1) * pageSize) : 0) + ' / ' + filtered.length;
            byId('prev').disabled = page === 0;
            byId('next').disabled = (page + 1) * pageSize >= filtered.length;
          }

          function detail(parent,label,data) {
            const details = node('details');
            details.append(node('summary',label),node('pre',JSON.stringify(data,null,2)));
            parent.append(details);
          }

          function timeline() {
            const bars = new Array(32).fill(0);
            if (filtered.length) {
              const left = Math.min(filtered[0].time,filtered.at(-1).time);
              const span = Math.abs(filtered[0].time - filtered.at(-1).time) || 1;
              for (const {time} of filtered) bars[Math.min(31,Math.floor(32 * (time - left) / span))]++;
            }
            const max = Math.max(1,...bars);
            const timeline = byId('timeline');
            timeline.replaceChildren();
            for (const count of bars) {
              const bar = node('div');
              bar.className = 'bar';
              bar.title = String(count);
              bar.style.height = (count / max * 100) + '%';
              timeline.append(bar);
            }
          }

          for (const id of ['query','level','category','from','to','sort'])
            byId(id).addEventListener('input',() => draw(true));
          byId('prev').addEventListener('click',() => { page--; draw(); });
          byId('next').addEventListener('click',() => { page++; draw(); });
          byId('theme').addEventListener('click',() =>
            document.documentElement.dataset.theme = document.documentElement.dataset.theme === 'light' ? 'dark' : 'light');
          byId('export').addEventListener('click',() => {
            const blob = new Blob(filtered.map(item => JSON.stringify(item.event) + '\n'), {type:'application/x-ndjson'});
            const url = URL.createObjectURL(blob);
            const link = node('a');
            link.href = url;
            link.download = 'pulse-filtered.jsonl';
            link.click();
            setTimeout(() => URL.revokeObjectURL(url),500);
          });
          draw();
        </script>
        </body></html>
        """;
}
