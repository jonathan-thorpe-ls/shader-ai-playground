# Sonosthesia JSON

One reader and writer of JSON, in the assembly `Sonosthesia.Json`, which
refers to nothing and has no engine references.

```csharp
using Sonosthesia.Json;

var file = (JsonObject)JsonText.Parse(text);
string name = file["name"] as string;
file["version"] = 2.0;
string written = JsonText.Write(file, JsonStyle.Indented);
```

A value is a `JsonObject`, a `List<object>`, a `string`, a `double`, a
`bool` or `null`. An object keeps the order of its members, so a file read
and written again keeps the order it had. `JsonText.Parse` throws a
`FormatException` that says where a text is wrong; `JsonText.TryParse`
gives it as a message. A text nested deeper than 64 levels is refused.

Use `JsonUtility` for a serializable Unity type with fixed fields, and
this for a document whose members are not known beforehand, or in an
assembly that may not name Unity.
