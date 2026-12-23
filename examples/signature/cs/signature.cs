// 서비스 간 메시지 서명 C# 예제. 규칙은 ../ts/signature.ts 머리말과 같다.
// .NET 10 파일 기반 실행: dotnet run signature.cs   (패키지 없이 돈다. 실패하면 종료 코드 1)

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

var file = JsonNode.Parse(File.ReadAllText(Path.Combine("..", "vectors", "signature.json")))!;
var key = file["key"]!.GetValue<string>();
var failed = 0;

foreach (var v in file["vectors"]!.AsArray())
{
    var payload = JsonNode.Parse(v!["json"]!.GetValue<string>());
    var c = Signature.Canonical(payload);
    var s = Signature.Sign(payload, key);
    var ok = c == v["canonical"]!.GetValue<string>() && s == v["hmac"]!.GetValue<string>();
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {c}");
}

Console.WriteLine(failed == 0 ? "모든 벡터 일치" : $"{failed}건 불일치");
return failed == 0 ? 0 : 1;

static class Signature
{
    // 기본 인코더는 한글과 + 같은 문자를 \uXXXX 로 바꾼다. 다른 언어와 어긋나므로 완화된 인코더를 쓴다.
    static readonly JsonSerializerOptions Opts = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Canonical(JsonNode? node)
    {
        var sb = new StringBuilder();
        Write(sb, node);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, JsonNode? node)
    {
        switch (node)
        {
            case null:
                sb.Append("null");
                break;
            case JsonObject o:
                sb.Append('{');
                var first = true;
                foreach (var (k, child) in o.Where(p => p.Value is not null).OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonValue.Create(k).ToJsonString(Opts)).Append(':');
                    Write(sb, child);
                }
                sb.Append('}');
                break;
            case JsonArray a:
                sb.Append('[');
                var firstItem = true;
                foreach (var item in a.Where(x => x is not null))
                {
                    if (!firstItem) sb.Append(',');
                    firstItem = false;
                    Write(sb, item);
                }
                sb.Append(']');
                break;
            case JsonValue val when val.GetValueKind() == JsonValueKind.Number:
                // JsonNode 는 원문 표기("1.0")를 그대로 들고 있다. 그대로 쓰면 JS("1")와 어긋난다.
                var d = val.GetValue<double>();
                if (!double.IsFinite(d)) throw new InvalidOperationException("NaN, Infinity 는 쓸 수 없다");
                sb.Append(d == Math.Floor(d) && Math.Abs(d) < 9007199254740992d
                    ? ((long)d).ToString(CultureInfo.InvariantCulture)
                    : d.ToString("R", CultureInfo.InvariantCulture));
                break;
            default:
                sb.Append(node.ToJsonString(Opts));
                break;
        }
    }

    public static string Sign(JsonNode? payload, string key)
    {
        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(Canonical(payload)));
        return Convert.ToBase64String(mac);
    }
}
