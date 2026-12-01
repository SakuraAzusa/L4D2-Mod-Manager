using System;
using System.Collections.Generic;
using System.IO;

namespace L4D2ModManager.Core
{
    /// <summary>KeyValues 里的一条记录：要么只有值，要么挂一组子节点。</summary>
    public sealed class VdfNode
    {
        public string Value { get; internal set; }
        public Dictionary<string, VdfNode> Children { get; internal set; }

        public bool HasChildren => Children != null && Children.Count > 0;

        public VdfNode this[string key] =>
            Children != null && Children.TryGetValue(key, out var node) ? node : null;

        public string Get(string key, string fallback = null) => this[key]?.Value ?? fallback;

        public int GetInt(string key, int fallback = 0) =>
            int.TryParse(Get(key), out int v) ? v : fallback;

        public long GetLong(string key, long fallback = 0) =>
            long.TryParse(Get(key), out long v) ? v : fallback;

        public bool GetBool(string key) => Get(key) == "1";
    }

    /// <summary>
    /// 极简 KeyValues（VDF）解析：只要够读 Steam 的 loginusers.vdf / *_subscriptions.vdf 就行。
    /// 支持 «键 值» 和 «键 { … }»、// 注释、可选的引号；看不懂的内容跳过。
    /// </summary>
    public static class Vdf
    {
        private const int MaxDepth = 64;

        public static VdfNode Parse(string text)
        {
            var root = NewNode();
            if (string.IsNullOrEmpty(text)) return root;

            var reader = new Reader(text.TrimStart('\uFEFF'));
            ParseInto(root, reader, 0);
            return root;
        }

        public static VdfNode ParseFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    return Parse(File.ReadAllText(path));
            }
            catch
            {
                // 文件被 Steam 独占或编码异常时当作空配置，调用方按「没读到」处理
            }
            return NewNode();
        }

        private static VdfNode NewNode() =>
            new VdfNode { Children = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase) };

        private static void ParseInto(VdfNode parent, Reader reader, int depth)
        {
            if (depth > MaxDepth) return;

            while (true)
            {
                string key = reader.Next();
                if (key == null) return;
                if (key == "}") return;      // 提前遇到右括号，交回上一层
                if (key == "{") continue;    // 容错：孤立的左括号

                string token = reader.Next();
                if (token == null) return;

                if (token == "{")
                {
                    var child = NewNode();
                    parent.Children[key] = child;
                    ParseInto(child, reader, depth + 1);
                }
                else if (token == "}")
                {
                    // 键后面直接跟右括号：记成空值，这一层结束
                    parent.Children[key] = new VdfNode { Value = "" };
                    return;
                }
                else
                {
                    parent.Children[key] = new VdfNode { Value = token };
                }
            }
        }

        private sealed class Reader
        {
            private readonly string _text;
            private int _pos;

            public Reader(string text) { _text = text ?? ""; }

            /// <summary>下一个记号：字符串值、"{ "、"}"，读完返回 null。</summary>
            public string Next()
            {
                SkipBlank();
                if (_pos >= _text.Length) return null;

                char c = _text[_pos];
                if (c == '{' || c == '}')
                {
                    _pos++;
                    return c.ToString();
                }

                if (c == '"') return ReadQuoted();

                int start = _pos;
                while (_pos < _text.Length)
                {
                    char ch = _text[_pos];
                    if (char.IsWhiteSpace(ch) || ch == '{' || ch == '}') break;
                    _pos++;
                }
                return _text.Substring(start, _pos - start);
            }

            private string ReadQuoted()
            {
                _pos++;     // 跳过开引号
                var sb = new System.Text.StringBuilder();
                while (_pos < _text.Length)
                {
                    char ch = _text[_pos++];
                    if (ch == '\\' && _pos < _text.Length)
                    {
                        sb.Append(_text[_pos++]);
                        continue;
                    }
                    if (ch == '"') break;
                    sb.Append(ch);
                }
                return sb.ToString();
            }

            private void SkipBlank()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (char.IsWhiteSpace(c)) { _pos++; continue; }
                    if (c == '/' && _pos + 1 < _text.Length && _text[_pos + 1] == '/')
                    {
                        while (_pos < _text.Length && _text[_pos] != '\n') _pos++;
                        continue;
                    }
                    break;
                }
            }
        }
    }
}
