using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace YandexGames
{
    /// <summary>
    /// Small dependency-free JSON parser/serializer for WebGL builds.
    /// Keeps dictionaries and lists so SDK responses can be inspected freely.
    /// </summary>
    public static class Json
    {
        public static object Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            return new Parser(json).ParseValue();
        }

        public static string Serialize(object value)
        {
            var builder = new StringBuilder(256);
            new Serializer(builder).Write(value);
            return builder.ToString();
        }

        public static Dictionary<string, object> AsDictionary(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static List<object> AsList(object value)
        {
            return value as List<object>;
        }

        public static Dictionary<string, object> GetDictionary(
            this Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            return source.TryGetValue(key, out object value) ? value as Dictionary<string, object> : null;
        }

        public static List<object> GetList(this Dictionary<string, object> source, string key)
        {
            if (source == null) return null;
            return source.TryGetValue(key, out object value) ? value as List<object> : null;
        }

        public static string GetString(this Dictionary<string, object> source, string key, string fallback = "")
        {
            if (source == null || !source.TryGetValue(key, out object value) || value == null) return fallback;
            return value as string ?? Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
        }

        public static int GetInt(this Dictionary<string, object> source, string key, int fallback = 0)
        {
            if (source == null || !source.TryGetValue(key, out object value) || value == null) return fallback;
            try
            {
                if (value is long l) return (int)l;
                if (value is double d) return (int)d;
                if (value is int i) return i;
                if (int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) return parsed;
            }
            catch { }
            return fallback;
        }

        public static long GetLong(this Dictionary<string, object> source, string key, long fallback = 0)
        {
            if (source == null || !source.TryGetValue(key, out object value) || value == null) return fallback;
            try
            {
                if (value is long l) return l;
                if (value is double d) return (long)d;
                if (value is int i) return i;
                if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)) return parsed;
            }
            catch { }
            return fallback;
        }

        public static bool GetBool(this Dictionary<string, object> source, string key, bool fallback = false)
        {
            if (source == null || !source.TryGetValue(key, out object value) || value == null) return fallback;
            if (value is bool b) return b;
            if (value is long l) return l != 0;
            if (value is double d) return Math.Abs(d) > double.Epsilon;
            if (bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out bool parsed)) return parsed;
            return fallback;
        }

        private sealed class Parser
        {
            private readonly string _json;
            private int _index;

            public Parser(string json)
            {
                _json = json;
                _index = 0;
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (_index >= _json.Length) throw new FormatException("Unexpected end of JSON");
                char c = _json[_index];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default: return ParseNumber();
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                var result = new Dictionary<string, object>();
                _index++;
                SkipWhitespace();
                if (Peek('}'))
                {
                    _index++;
                    return result;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (!Peek('"')) throw new FormatException("Expected object key at " + _index);
                    string key = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    result[key] = ParseValue();
                    SkipWhitespace();
                    if (Peek('}'))
                    {
                        _index++;
                        return result;
                    }
                    Expect(',');
                }
            }

            private List<object> ParseArray()
            {
                var result = new List<object>();
                _index++;
                SkipWhitespace();
                if (Peek(']'))
                {
                    _index++;
                    return result;
                }

                while (true)
                {
                    result.Add(ParseValue());
                    SkipWhitespace();
                    if (Peek(']'))
                    {
                        _index++;
                        return result;
                    }
                    Expect(',');
                }
            }

            private string ParseString()
            {
                Expect('"');
                var builder = new StringBuilder();
                while (_index < _json.Length)
                {
                    char c = _json[_index++];
                    if (c == '"') return builder.ToString();
                    if (c != '\\')
                    {
                        builder.Append(c);
                        continue;
                    }

                    if (_index >= _json.Length) throw new FormatException("Bad escape");
                    char escape = _json[_index++];
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (_index + 4 > _json.Length) throw new FormatException("Bad unicode escape");
                            string hex = _json.Substring(_index, 4);
                            _index += 4;
                            builder.Append((char)Convert.ToInt32(hex, 16));
                            break;
                        default: throw new FormatException("Unknown escape \\" + escape);
                    }
                }
                throw new FormatException("Unterminated string");
            }

            private object ParseNumber()
            {
                int start = _index;
                while (_index < _json.Length)
                {
                    char c = _json[_index];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _index++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = _json.Substring(start, _index - start);
                if (token.IndexOf('.') < 0 && token.IndexOf('e') < 0 && token.IndexOf('E') < 0
                    && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer))
                {
                    return integer;
                }
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                {
                    return number;
                }
                throw new FormatException("Bad number: " + token);
            }

            private void SkipWhitespace()
            {
                while (_index < _json.Length && char.IsWhiteSpace(_json[_index])) _index++;
            }

            private bool Peek(char c)
            {
                return _index < _json.Length && _json[_index] == c;
            }

            private void Expect(char c)
            {
                SkipWhitespace();
                if (_index >= _json.Length || _json[_index] != c)
                {
                    throw new FormatException("Expected '" + c + "' at " + _index);
                }
                _index++;
            }

            private void Expect(string value)
            {
                if (_index + value.Length > _json.Length ||
                    string.CompareOrdinal(_json, _index, value, 0, value.Length) != 0)
                {
                    throw new FormatException("Expected " + value + " at " + _index);
                }
                _index += value.Length;
            }
        }

        private sealed class Serializer
        {
            private readonly StringBuilder _builder;

            public Serializer(StringBuilder builder)
            {
                _builder = builder;
            }

            public void Write(object value)
            {
                if (value == null)
                {
                    _builder.Append("null");
                    return;
                }

                if (value is string text)
                {
                    WriteString(text);
                    return;
                }
                if (value is bool boolean)
                {
                    _builder.Append(boolean ? "true" : "false");
                    return;
                }
                if (value is int || value is long || value is short || value is byte ||
                    value is uint || value is ulong || value is ushort || value is sbyte)
                {
                    _builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
                }
                if (value is float || value is double || value is decimal)
                {
                    double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    if (double.IsNaN(number) || double.IsInfinity(number)) _builder.Append('0');
                    else _builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (value is IDictionary dictionary)
                {
                    _builder.Append('{');
                    bool first = true;
                    foreach (DictionaryEntry entry in dictionary)
                    {
                        if (!first) _builder.Append(',');
                        first = false;
                        WriteString(Convert.ToString(entry.Key, CultureInfo.InvariantCulture));
                        _builder.Append(':');
                        Write(entry.Value);
                    }
                    _builder.Append('}');
                    return;
                }
                if (value is IEnumerable enumerable)
                {
                    _builder.Append('[');
                    bool first = true;
                    foreach (object item in enumerable)
                    {
                        if (!first) _builder.Append(',');
                        first = false;
                        Write(item);
                    }
                    _builder.Append(']');
                    return;
                }

                WriteString(Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            private void WriteString(string value)
            {
                if (value == null)
                {
                    _builder.Append("null");
                    return;
                }

                _builder.Append('"');
                foreach (char c in value)
                {
                    switch (c)
                    {
                        case '"': _builder.Append("\\\""); break;
                        case '\\': _builder.Append("\\\\"); break;
                        case '\b': _builder.Append("\\b"); break;
                        case '\f': _builder.Append("\\f"); break;
                        case '\n': _builder.Append("\\n"); break;
                        case '\r': _builder.Append("\\r"); break;
                        case '\t': _builder.Append("\\t"); break;
                        default:
                            if (c < 32)
                            {
                                _builder.Append("\\u");
                                _builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                _builder.Append(c);
                            }
                            break;
                    }
                }
                _builder.Append('"');
            }
        }
    }
}
