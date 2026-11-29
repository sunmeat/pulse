# Файли логів та експорт

`WriteTo.File` визначає формат за розширенням. Його можна явно змінити через `PulseFileFormat`. Файли використовують UTF-8, окрім CBOR.

| Режим | Розширення |
| --- | --- |
| Запис у кінець | .log, .txt, .jsonl, .ndjson, .csv, .tsv |
| Цілісний документ | .json, .xml, .yaml, .yml, .toml, .html, .htm, .md, .cbor |

```csharp
await Pulse.ExportAsync("logs/app.jsonl", "logs/archive.cbor");
await foreach (var item in Pulse.ReadAsync("logs/app.jsonl"))
    Console.WriteLine(item.Message);
```

Канал цілісного документа дописує до сусіднього журналу `.pulse.jsonl` й атомарно замінює звіт під час скидання. Після перерваного запису незавершений останній рядок JSONL видаляється під час повторного відкриття. Ротуйте журнали з дописуванням та експортуйте потрібні сегменти окремо. Якщо перевищено обмеження експорту, попередній файл зберігається.

JSON, JSONL, YAML і CBOR містять поля події. У TOML повний JSON зберігається в таблиці кожної події. XML містить вкладені значення у вигляді тексту JSON. CSV, TSV, Markdown і простий текст призначені насамперед для перегляду. `Pulse.Read` і `ReadAsync` читають JSONL.
