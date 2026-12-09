// PORT: new file (not in the original). MIT license, same as the rest of the port.
//
// Runs MonoGame's stock EffectProcessor, then post-processes the MGFX blob (MgfxPatcher) so the
// effect's parameters behave like XNA's for the same .fx file: uniforms the compiler dropped are
// added back (Kodu looks up and sets parameters that some effects declare but never use, e.g.
// Billboard.fx's WorldMatrix), initializer defaults are applied, matrices get their declared
// size, and constant buffers / GLSL registers are laid out consistently.
//
// The parameter information comes from the HLSL source itself (HlslUniformScanner), because the
// compiled shaders only describe what they use.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using Microsoft.Xna.Framework.Graphics;

namespace Boku.ContentPipeline.Effects
{
    [ContentProcessor(DisplayName = "Kodu Effect (XNA-compatible parameters)")]
    public class KoduEffectProcessor : EffectProcessor
    {
        public override CompiledEffectContent Process(EffectContent input, ContentProcessorContext context)
        {
            // The original shaders' intended X3206/X3576 warnings are counted instead of printed (HlslWarningFilter.cs).
            var quietContext = new HlslWarningFilterContext(context);
            CompiledEffectContent compiled = base.Process(input, quietContext);

            string sourceFile = input.Identity?.SourceFilename;
            if (quietContext.FilterLogger.Dropped.Count > 0)
                context.Logger.LogMessage("{0}: ignored intended HLSL warnings: {1}", Path.GetFileName(sourceFile),
                    string.Join(", ", quietContext.FilterLogger.Dropped.Select(d => d.Key + " x" + d.Value)));
            List<HlslUniform> declared = HlslUniformScanner.Scan(input.EffectCode, sourceFile, context.Logger);

            byte[] code = compiled.GetEffectCode();
            MgfxPatcher.CurrentEffectName = Path.GetFileNameWithoutExtension(sourceFile)
                + (sourceFile != null && sourceFile.Replace('\\', '/').Contains("/ContentHiDef/") ? ".HiDef" : "");
            List<D3D9ShaderConstants> constantTables = D3D9ConstantTable.Compile(input, context, DebugMode == EffectProcessorDebugMode.Debug, Defines);
            MgfxPatcher.Result patched = MgfxPatcher.Patch(code, declared, constantTables);

            foreach (string warning in patched.Warnings)
                context.Logger.LogWarning(null, input.Identity, "{0}", warning);

            if (patched.Code == code)
                return compiled;

            if (patched.ResizedMatrices.Count > 0)
                context.Logger.LogMessage("{0}: restored declared size of: {1}",
                    Path.GetFileName(sourceFile), string.Join(", ", patched.ResizedMatrices));
            if (patched.SplitVertexShaders > 0)
                context.Logger.LogMessage("{0}: {1} vertex shader copies for (vertex, pixel) shader pairs",
                    Path.GetFileName(sourceFile), patched.SplitVertexShaders);
            if (patched.CtabRemapped.Count > 0)
                context.Logger.LogMessage("{0}: GLSL registers placed by the D3D constant table (MonoGame's offsets disagreed) in: {1}",
                    Path.GetFileName(sourceFile), string.Join(", ", patched.CtabRemapped));
            if (patched.RemappedShaders > 0)
                context.Logger.LogMessage("{0}: remapped GLSL uniform registers in {1} shader(s)",
                    Path.GetFileName(sourceFile), patched.RemappedShaders);
            if (patched.Defaults.Count > 0)
                context.Logger.LogMessage("{0}: applied initializer defaults: {1}",
                    Path.GetFileName(sourceFile), string.Join(", ", patched.Defaults));
            if (patched.AddedParameters.Count > 0)
                context.Logger.LogMessage("{0}: added {1} unused parameter(s): {2}",
                    Path.GetFileName(sourceFile), patched.AddedParameters.Count, string.Join(", ", patched.AddedParameters));

            return new CompiledEffectContent(patched.Code) { Identity = compiled.Identity, Name = compiled.Name };
        }
    }

    /// <summary>A top-level uniform found in HLSL source.</summary>
    public class HlslUniform
    {
        public string Name;
        public EffectParameterClass Class;
        public EffectParameterType Type;
        public int Rows;
        public int Columns;
        public int ArrayLength;     // 0 = not an array
        public float[] Default;     // initializer value (Rows * Columns floats), null if none

        public bool SameShape(HlslUniform o)
        {
            return Class == o.Class && Type == o.Type && Rows == o.Rows && Columns == o.Columns && ArrayLength == o.ArrayLength;
        }

        public override string ToString()
        {
            return string.Format("{0} {1}{2}x{3} {4}{5}", Class, Type, Rows, Columns, Name,
                ArrayLength > 0 ? "[" + ArrayLength + "]" : "");
        }
    }

    /// <summary>
    /// Finds top-level (global) uniform declarations in an effect file. Inlines #include "..."
    /// (each file once), skips function bodies, structs, techniques and sampler_state blocks.
    /// #if/#ifdef branches are NOT evaluated: a uniform in an inactive branch is still reported,
    /// which is harmless (it only adds an unused parameter).
    /// </summary>
    public static class HlslUniformScanner
    {
        static readonly HashSet<string> Modifiers = new HashSet<string>
        {
            "shared", "uniform", "extern", "const", "volatile", "row_major", "column_major", "precise", "nointerpolation",
        };

        public static List<HlslUniform> Scan(string code, string sourceFile, ContentBuildLogger logger)
        {
            var defines = new Dictionary<string, string>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var text = new StringBuilder();
            string baseDir = sourceFile != null ? Path.GetDirectoryName(Path.GetFullPath(sourceFile)) : Directory.GetCurrentDirectory();
            if (sourceFile != null)
                visited.Add(Path.GetFullPath(sourceFile));
            Flatten(code, baseDir, visited, defines, text, logger);

            var result = new List<HlslUniform>();
            var byName = new Dictionary<string, HlslUniform>();
            foreach (string statement in TopLevelStatements(text.ToString()))
            {
                foreach (HlslUniform u in ParseDeclaration(statement, defines, logger))
                {
                    HlslUniform prev;
                    if (byName.TryGetValue(u.Name, out prev))
                    {
                        if (!prev.SameShape(u) && logger != null)
                            logger.LogWarning(null, null, "Uniform '{0}' declared twice with different types ({1} / {2}); keeping the first.", u.Name, prev, u);
                        continue;
                    }
                    byName.Add(u.Name, u);
                    result.Add(u);
                }
            }
            return result;
        }

        static readonly Regex IncludeRx = new Regex("^\\s*#\\s*include\\s*[\"<]([^\">]+)[\">]", RegexOptions.Compiled);
        static readonly Regex DefineRx = new Regex("^\\s*#\\s*define\\s+([A-Za-z_]\\w*)(?:\\s+(.*))?$", RegexOptions.Compiled);

        static void Flatten(string code, string dir, HashSet<string> visited, Dictionary<string, string> defines, StringBuilder output, ContentBuildLogger logger)
        {
            code = StripComments(code);
            string[] lines = code.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.TrimStart().StartsWith("#"))
                {
                    output.AppendLine(line);
                    continue;
                }
                // Preprocessor directive, possibly continued with '\'.
                string directive = line;
                while (directive.EndsWith("\\") && i + 1 < lines.Length)
                    directive = directive.Substring(0, directive.Length - 1) + " " + lines[++i];
                output.AppendLine();

                Match m = IncludeRx.Match(directive);
                if (m.Success)
                {
                    string path = Path.GetFullPath(Path.Combine(dir, m.Groups[1].Value));
                    if (!File.Exists(path))
                    {
                        if (logger != null)
                            logger.LogWarning(null, null, "Include not found while scanning uniforms: {0}", path);
                        continue;
                    }
                    if (visited.Add(path))
                        Flatten(File.ReadAllText(path), Path.GetDirectoryName(path), visited, defines, output, logger);
                    continue;
                }
                m = DefineRx.Match(directive);
                if (m.Success && !defines.ContainsKey(m.Groups[1].Value))
                    defines[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            }
        }

        static string StripComments(string s)
        {
            var sb = new StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                }
                else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < s.Length && !(s[i] == '*' && s[i + 1] == '/'))
                    {
                        if (s[i] == '\n') sb.Append('\n');   // keep line structure for directives
                        i++;
                    }
                    i += 2;
                }
                else if (s[i] == '"')
                {
                    sb.Append(s[i++]);
                    while (i < s.Length && s[i] != '"' && s[i] != '\n') sb.Append(s[i++]);
                    if (i < s.Length) sb.Append(s[i++]);
                }
                else
                {
                    sb.Append(s[i++]);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Splits the flattened source into depth-0 statements. Brace blocks are dropped; a block
        /// that belongs to a function, technique, pass or cbuffer also ends the statement.
        /// </summary>
        static IEnumerable<string> TopLevelStatements(string s)
        {
            var buf = new StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    i++;
                    while (i < s.Length && s[i] != '"') i++;
                    i++;
                    buf.Append("\"\"");
                }
                else if (c == '{')
                {
                    int depth = 0;
                    do
                    {
                        if (s[i] == '{') depth++;
                        else if (s[i] == '}') depth--;
                        i++;
                    } while (i < s.Length && depth > 0);

                    string head = buf.ToString().Trim();
                    bool isFunction = head.Contains("(") && !head.Contains("=");
                    string first = head.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (isFunction || first.StartsWith("technique") || first == "pass" || first == "cbuffer" || first == "tbuffer")
                        buf.Clear();
                    else
                        buf.Append(" {} ");
                }
                else if (c == '<' && !buf.ToString().Contains("="))
                {
                    // Annotation block: "name : SEM < string x = "y"; > = init;"
                    int depth = 0;
                    do
                    {
                        if (s[i] == '<') depth++;
                        else if (s[i] == '>') depth--;
                        i++;
                    } while (i < s.Length && depth > 0);
                }
                else if (c == ';')
                {
                    i++;
                    string st = buf.ToString().Trim();
                    buf.Clear();
                    if (st.Length > 0)
                        yield return st;
                }
                else
                {
                    buf.Append(c);
                    i++;
                }
            }
        }

        static readonly Regex TypeRx = new Regex("^(float|half|double|int|uint|dword|bool)([1-4])?(?:x([1-4]))?$", RegexOptions.Compiled);
        static readonly Regex DeclRx = new Regex("^([A-Za-z_]\\w*)\\s*(?:\\[([^\\]]*)\\])?\\s*(?::[^=]*)?(?:=(.*))?$", RegexOptions.Compiled | RegexOptions.Singleline);
        /// <summary>
        /// Evaluates a constant initializer ("1.0f", "0.5f / 256.0f", "float3(1, 0.5, 0.5)",
        /// "float4x4(float4(...), ...)", "true") into count floats, in HLSL row-major reading order.
        /// A single value is broadcast, as HLSL does. Returns null for anything else.
        /// </summary>
        static float[] ParseInitializer(string init, int count)
        {
            try
            {
                var p = new ConstExprParser(init);
                float[] values = p.ParseList();
                if (!p.AtEnd)
                    return null;
                if (values.Length == 1 && count > 1)
                    return Enumerable.Repeat(values[0], count).ToArray();
                return values.Length == count ? values : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>Tiny recursive-descent evaluator for HLSL constant initializers.</summary>
        class ConstExprParser
        {
            readonly string s;
            int pos;

            public ConstExprParser(string s) { this.s = s; }

            public bool AtEnd { get { SkipWs(); return pos >= s.Length; } }

            void SkipWs() { while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++; }

            bool Eat(char c)
            {
                SkipWs();
                if (pos < s.Length && s[pos] == c) { pos++; return true; }
                return false;
            }

            // list := expr (',' expr)*   (values concatenated, as in constructor arguments)
            public float[] ParseList()
            {
                var all = new List<float>(ParseExpr());
                while (Eat(','))
                    all.AddRange(ParseExpr());
                return all.ToArray();
            }

            float[] ParseExpr()
            {
                float[] v = ParseTerm();
                while (true)
                {
                    if (Eat('+')) v = Combine(v, ParseTerm(), (a, b) => a + b);
                    else if (Eat('-')) v = Combine(v, ParseTerm(), (a, b) => a - b);
                    else return v;
                }
            }

            float[] ParseTerm()
            {
                float[] v = ParseFactor();
                while (true)
                {
                    if (Eat('*')) v = Combine(v, ParseFactor(), (a, b) => a * b);
                    else if (Eat('/')) v = Combine(v, ParseFactor(), (a, b) => a / b);
                    else return v;
                }
            }

            float[] ParseFactor()
            {
                SkipWs();
                if (Eat('-')) return ParseFactor().Select(x => -x).ToArray();
                if (Eat('+')) return ParseFactor();
                if (Eat('('))
                {
                    float[] v = ParseExpr();
                    if (!Eat(')')) throw new FormatException();
                    return v;
                }
                if (pos < s.Length && (char.IsLetter(s[pos]) || s[pos] == '_'))
                {
                    int start = pos;
                    while (pos < s.Length && (char.IsLetterOrDigit(s[pos]) || s[pos] == '_')) pos++;
                    string ident = s.Substring(start, pos - start);
                    if (ident == "true") return new[] { 1f };
                    if (ident == "false") return new[] { 0f };
                    if (!Eat('(')) throw new FormatException();      // a name we can't resolve
                    float[] args = ParseList();
                    if (!Eat(')')) throw new FormatException();
                    return args;                                        // floatN(...) / floatRxC(...)
                }
                int numStart = pos;
                while (pos < s.Length && (char.IsDigit(s[pos]) || s[pos] == '.' || s[pos] == 'e' || s[pos] == 'E'
                       || ((s[pos] == '-' || s[pos] == '+') && pos > numStart && (s[pos - 1] == 'e' || s[pos - 1] == 'E'))))
                    pos++;
                string num = s.Substring(numStart, pos - numStart);
                if (pos < s.Length && "fFhHlL".IndexOf(s[pos]) >= 0) pos++;
                float value;
                if (num.Length == 0 || !float.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    throw new FormatException();
                return new[] { value };
            }

            static float[] Combine(float[] a, float[] b, Func<float, float, float> op)
            {
                if (a.Length == b.Length) return a.Select((x, i) => op(x, b[i])).ToArray();
                if (a.Length == 1) return b.Select(y => op(a[0], y)).ToArray();
                if (b.Length == 1) return a.Select(x => op(x, b[0])).ToArray();
                throw new FormatException();
            }
        }

        static IEnumerable<HlslUniform> ParseDeclaration(string st, Dictionary<string, string> defines, ContentBuildLogger logger)
        {
            st = Regex.Replace(st, "\\s+", " ").Trim();
            // Drop any initializer before splitting so commas inside "= {1,2}" or "= float2(1,2)" don't split.
            List<string> tokens = st.Split(' ').ToList();
            int t = 0;
            while (t < tokens.Count && Modifiers.Contains(tokens[t])) t++;
            if (t >= tokens.Count || tokens[t] == "static" || tokens[t] == "struct" || tokens[t] == "typedef")
                yield break;
            if (tokens.Take(t).Contains("static"))
                yield break;

            string typeName = tokens[t];
            HlslUniform proto = MapType(typeName);
            if (proto == null)
                yield break;    // samplers, structs, strings, technique-like leftovers

            string rest = string.Join(" ", tokens.Skip(t + 1));
            foreach (string decl in SplitDeclarators(rest))
            {
                Match m = DeclRx.Match(decl.Trim());
                if (!m.Success)
                    continue;
                var u = new HlslUniform
                {
                    Name = m.Groups[1].Value,
                    Class = proto.Class,
                    Type = proto.Type,
                    Rows = proto.Rows,
                    Columns = proto.Columns,
                };
                if (m.Groups[2].Success)
                {
                    int n;
                    if (!TryEvalInt(m.Groups[2].Value, defines, out n) || n <= 0)
                    {
                        if (logger != null)
                            logger.LogWarning(null, null, "Can't size array uniform '{0}[{1}]'; skipped.", u.Name, m.Groups[2].Value);
                        continue;
                    }
                    u.ArrayLength = n;
                }
                else if (m.Groups[3].Success)
                {
                    u.Default = ParseInitializer(m.Groups[3].Value, u.Rows * u.Columns);
                    if (u.Default != null && u.Class == EffectParameterClass.Matrix)
                    {
                        // HLSL lists matrix values row by row; MonoGame's parameter data is
                        // column-major (EffectParameter.SetValue(Matrix): data[c * Rows + r] = M[r][c]).
                        var colMajor = new float[u.Default.Length];
                        for (int r = 0; r < u.Rows; r++)
                            for (int c = 0; c < u.Columns; c++)
                                colMajor[c * u.Rows + r] = u.Default[r * u.Columns + c];
                        u.Default = colMajor;
                    }
                    if (u.Default == null && logger != null && u.Class != EffectParameterClass.Object)
                        logger.LogMessage("Initializer of '{0}' not understood ({1}); default stays zero.", u.Name, m.Groups[3].Value.Trim());
                }
                yield return u;
            }
        }

        static IEnumerable<string> SplitDeclarators(string s)
        {
            int depth = 0;
            var cur = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '(' || c == '{' || c == '[') depth++;
                else if (c == ')' || c == '}' || c == ']') depth--;
                if (c == ',' && depth == 0)
                {
                    yield return cur.ToString();
                    cur.Clear();
                    continue;
                }
                cur.Append(c);
            }
            if (cur.Length > 0)
                yield return cur.ToString();
        }

        static bool TryEvalInt(string expr, Dictionary<string, string> defines, out int value)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                expr = Regex.Replace(expr, "/[/*].*$", "").Trim();
                while (expr.StartsWith("(") && expr.EndsWith(")"))
                    expr = expr.Substring(1, expr.Length - 2).Trim();
                if (int.TryParse(expr, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    return true;
                string def;
                if (!defines.TryGetValue(expr, out def))
                    break;
                expr = def;
            }
            value = 0;
            return false;
        }

        static HlslUniform MapType(string typeName)
        {
            switch (typeName)
            {
                case "texture":
                case "Texture":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture };
                case "texture1D":
                case "Texture1D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture1D };
                case "texture2D":
                case "Texture2D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture2D };
                case "texture3D":
                case "Texture3D":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.Texture3D };
                case "textureCUBE":
                case "TextureCube":
                case "TextureCUBE":
                    return new HlslUniform { Class = EffectParameterClass.Object, Type = EffectParameterType.TextureCube };
                case "matrix":
                    return new HlslUniform { Class = EffectParameterClass.Matrix, Type = EffectParameterType.Single, Rows = 4, Columns = 4 };
                case "vector":
                    return new HlslUniform { Class = EffectParameterClass.Vector, Type = EffectParameterType.Single, Rows = 1, Columns = 4 };
            }

            Match m = TypeRx.Match(typeName);
            if (!m.Success)
                return null;

            EffectParameterType type;
            switch (m.Groups[1].Value)
            {
                case "bool": type = EffectParameterType.Bool; break;
                case "int":
                case "uint":
                case "dword": type = EffectParameterType.Int32; break;
                default: type = EffectParameterType.Single; break;
            }
            if (m.Groups[3].Success)
            {
                return new HlslUniform
                {
                    Class = EffectParameterClass.Matrix, Type = type,
                    Rows = int.Parse(m.Groups[2].Value), Columns = int.Parse(m.Groups[3].Value),
                };
            }
            if (m.Groups[2].Success)
                return new HlslUniform { Class = EffectParameterClass.Vector, Type = type, Rows = 1, Columns = int.Parse(m.Groups[2].Value) };
            return new HlslUniform { Class = EffectParameterClass.Scalar, Type = type, Rows = 1, Columns = 1 };
        }
    }

}
