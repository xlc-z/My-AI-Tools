using System;
using System.Globalization;
using System.Text;

namespace MusicUnlock.UI
{
    /// <summary>
    /// 轻量 JSON 工具：只用于界面与 Python 桥接脚本之间传递扁平任务/事件对象，
    /// 避免引入 System.Web.Extensions 等重型程序集（保持界面 exe 体积与内存占用都很小）。
    /// </summary>
    internal static class MiniJson
    {
        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string GetString(string json, string key)
        {
            int i = 0;
            if (!EnterObject(json, ref i)) return null;
            while (i < json.Length)
            {
                SkipWs(json, ref i);
                if (i >= json.Length) return null;
                if (json[i] == '}') return null;
                string k = ReadString(json, ref i);
                if (k == null) return null;
                SkipWs(json, ref i);
                if (i >= json.Length || json[i] != ':') return null;
                i++;
                SkipWs(json, ref i);
                if (i >= json.Length) return null;
                if (k == key)
                {
                    if (json[i] == '"') return ReadString(json, ref i);
                    if (json[i] == 'n') return null;
                    int start = i;
                    while (i < json.Length && json[i] != ',' && json[i] != '}' && !char.IsWhiteSpace(json[i])) i++;
                    return json.Substring(start, i - start);
                }
                SkipValue(json, ref i);
                SkipWs(json, ref i);
                if (i < json.Length && json[i] == ',') { i++; continue; }
                if (i < json.Length && json[i] == '}') return null;
            }
            return null;
        }

        public static int GetInt(string json, string key, int fallback)
        {
            string s = GetString(json, key);
            int v;
            if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        private static bool EnterObject(string json, ref int i)
        {
            if (json == null) return false;
            SkipWs(json, ref i);
            if (i >= json.Length || json[i] != '{') return false;
            i++;
            return true;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static string ReadString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return null;
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) return null;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) return null;
                        int code;
                        if (!int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) return null;
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            return null;
        }

        private static void SkipValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return;
            char c = s[i];
            if (c == '"') { ReadString(s, ref i); return; }
            if (c == '{' || c == '[')
            {
                char open = c, close = c == '{' ? '}' : ']';
                int depth = 0;
                while (i < s.Length)
                {
                    char ch = s[i];
                    if (ch == '"') { ReadString(s, ref i); continue; }
                    if (ch == open) depth++;
                    else if (ch == close)
                    {
                        depth--;
                        i++;
                        if (depth <= 0) return;
                        continue;
                    }
                    i++;
                }
                return;
            }
            while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']' && !char.IsWhiteSpace(s[i])) i++;
        }
    }
}
