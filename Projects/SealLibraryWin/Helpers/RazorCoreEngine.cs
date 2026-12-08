//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using RazorEngineCore;

namespace Seal.Helpers
{
    /// <summary>
    /// Marker for content that must be emitted RAW (not HTML-encoded), mirroring the fork's IEncodedString/RawString.
    /// Produced by SealCoreTemplateBase.Raw(...) and .Include(...).
    /// </summary>
    public sealed class RawContent
    {
        /// <summary>
        /// The raw string value
        /// </summary>
        public readonly string Value;
        /// <summary>
        /// Constructor from a string value
        /// </summary>
        public RawContent(string v) { Value = v ?? ""; }
        /// <summary>
        /// Returns the raw string value
        /// </summary>
        public override string ToString() => Value;
    }

    /// <summary>
    /// Base template every Seal Razor template/partial compiles against when RazorHelper.UseRazorCore is on.
    /// Reproduces the Antaris fork contract used by Seal templates:
    ///  - bare @expr is HTML-encoded by default; @Raw(...) is emitted raw
    ///  - @Include(key, model) resolves a previously-compiled partial BY KEY and emits it raw (nestable)
    ///  - a dynamic ViewBag shared down the include chain
    /// </summary>
    public class SealCoreTemplateBase : RazorEngineTemplateBase
    {
        /// <summary>Dynamic state bag, shared with included partials (fork parity).</summary>
        public dynamic ViewBag { get; set; }

        /// <summary>@expr -> HTML-encode unless it is already raw content.</summary>
        public override void Write(object obj)
        {
            if (obj is RawContent rc) base.WriteLiteral(rc.Value);
            else base.WriteLiteral(WebUtility.HtmlEncode(obj?.ToString() ?? ""));
        }

        /// <summary>
        /// @expr inside an HTML attribute (attr="@expr") -> HTML-encode unless it is already raw content.
        /// The RazorEngineCore base writes the attribute values unchanged (it does not go through Write), the Antaris fork encoded them.
        /// Literal parts of the attribute written in the template are kept as-is.
        /// </summary>
        public override void WriteAttributeValue(string prefix, int prefixOffset, object value, int valueOffset, int valueLength, bool isLiteral)
        {
            if (value is RawContent rc) value = rc.Value;
            else if (!isLiteral && value != null) value = WebUtility.HtmlEncode(value.ToString());
            base.WriteAttributeValue(prefix, prefixOffset, value, valueOffset, valueLength, isLiteral);
        }

        /// <summary>@Raw(...) -> emit as-is.</summary>
        public RawContent Raw(object value) => new RawContent(value?.ToString() ?? "");

        /// <summary>@Include(key, model) -> run the partial cached under 'name' and emit its output raw.</summary>
        public RawContent Include(string name, object model = null, Type modelType = null)
            => new RawContent(RazorCoreEngine.Run(name, model, ViewBag));
    }

    /// <summary>
    /// RazorEngineCore-backed replacement for the bits of the Antaris fork that Seal uses:
    /// a string-keyed compiled-template cache with optional on-disk persistence (RazorCacheDirectory).
    /// Reached only via RazorHelper when UseRazorCore is enabled.
    /// </summary>
    public static class RazorCoreEngine
    {
        static readonly IRazorEngine _engine = new RazorEngineCore.RazorEngine();
        static readonly ConcurrentDictionary<string, IRazorEngineCompiledTemplate<SealCoreTemplateBase>> _cache = new();
        static readonly object _lock = new object();

        /// <summary>
        /// Version stamp folded into every persisted cache file name so a compiled assembly built
        /// against an older base template / helper API is never reused after a Seal upgrade.
        /// </summary>
        static readonly string _engineVersion =
            typeof(SealCoreTemplateBase).Assembly.GetName().Version?.ToString() ?? "0";

        /// <summary>
        /// Returns true if a compiled template is cached under the given key
        /// </summary>
        public static bool IsTemplateCached(string key) => !string.IsNullOrEmpty(key) && _cache.ContainsKey(key);

        /// <summary>
        /// Run a RazorEngineCore call with no ambient SynchronizationContext. RazorEngineCore's synchronous
        /// Compile/SaveToFile/LoadFromFile/Run wrap async work with GetAwaiter().GetResult(); on a UI thread
        /// (WinForms designer) the captured context would deadlock. Clearing it lets continuations run inline.
        /// </summary>
        static T NoSyncContext<T>(Func<T> func)
        {
            var ctx = SynchronizationContext.Current;
            if (ctx == null) return func();
            SynchronizationContext.SetSynchronizationContext(null);
            try { return func(); }
            finally { SynchronizationContext.SetSynchronizationContext(ctx); }
        }

        /// <summary>
        /// Stable, filesystem-safe file name BOUND TO THE SCRIPT CONTENT (not the logical cache key).
        /// Binding the name to the content (plus the engine version) means any change to the script
        /// yields a different file, so a stale or mismatched persisted assembly is never silently
        /// trusted, and a DLL compiled for one script can never be reused for a different script that
        /// happens to share a key. (The repository 'Assemblies' tree — including this RazorCache
        /// folder — is loaded as in-process code and must be writable only by the service account.)
        /// </summary>
        static string CacheFileName(string script)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(_engineVersion + "\0" + (script ?? "")));
            return Convert.ToHexString(hash) + ".dll";
        }

        /// <summary>
        /// Compile 'script' under 'key' (no-op if already cached). When cacheDir is set, a persisted
        /// assembly is reused (and invalidated by lastModification), mirroring GetGlobalAssemblyCache/SaveAssemblyInCache.
        /// </summary>
        public static void Compile(string script, string key, string cacheDir, DateTime? lastModification)
        {
            if (string.IsNullOrEmpty(script) || string.IsNullOrEmpty(key) || _cache.ContainsKey(key)) return;

            lock (_lock)
            {
                if (_cache.ContainsKey(key)) return;

                string dll = string.IsNullOrEmpty(cacheDir) ? null : Path.Combine(cacheDir, CacheFileName(script));

                // 1) reuse a persisted assembly if present and not stale
                if (dll != null && File.Exists(dll))
                {
                    if (lastModification != null && lastModification.Value > File.GetLastWriteTime(dll))
                    {
                        try { File.Delete(dll); } catch { }
                    }
                    else
                    {
                        try
                        {
                            _cache[key] = NoSyncContext(() => RazorEngineCompiledTemplate<SealCoreTemplateBase>.LoadFromFile(dll));
                            return;
                        }
                        catch { /* fall through to recompile */ }
                    }
                }

                // 2) compile fresh, referencing every currently loaded assembly (== UseCurrentAssembliesReferenceResolver)
                RazorHelper.LoadRazorAssemblies();
                IRazorEngineCompiledTemplate<SealCoreTemplateBase> compiled;
                int headerLines = 0;
                try
                {
                    compiled = NoSyncContext(() => _engine.Compile<SealCoreTemplateBase>(script, b => { headerLines = ConfigureBuilder(b); }));
                }
                catch (RazorEngineCompilationException ex)
                {
                    throw ToTemplateCompilationException(ex, headerLines);
                }

                _cache[key] = compiled;

                // 3) persist for next time
                if (dll != null)
                {
                    try { Directory.CreateDirectory(cacheDir); NoSyncContext<object>(() => { compiled.SaveToFile(dll); return null; }); } catch { }
                }
            }
        }

        /// <summary>
        /// Set the default namespaces and the assembly references of a compilation.
        /// Returns the number of directive lines RazorEngineCore prepends to the template.
        /// </summary>
        static int ConfigureBuilder(IRazorEngineCompilationOptionsBuilder b)
        {
            // default namespaces (parity with the fork's TemplateServiceConfiguration)
            b.AddUsing("System");
            b.AddUsing("System.Collections.Generic");
            b.AddUsing("System.Linq");
            b.AddUsing("System.Threading.Tasks");

            foreach (var a in CurrentAssemblies())
            {
                try { b.AddAssemblyReference(a); } catch { }
            }

            // RazorEngineCore prepends '@inherits ...' plus one '@using' per DefaultUsings entry to the
            // template before parsing it: the #line pragmas of the generated code are shifted by that much.
            return 1 + b.Options.DefaultUsings.Count;
        }

        /// <summary>
        /// Every currently loaded assembly having a file location (== UseCurrentAssembliesReferenceResolver)
        /// </summary>
        static List<System.Reflection.Assembly> CurrentAssemblies()
        {
            var result = new List<System.Reflection.Assembly>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic) continue;
                string loc; try { loc = a.Location; } catch { continue; }
                if (string.IsNullOrEmpty(loc) || !seen.Add(loc)) continue;
                result.Add(a);
            }
            return result;
        }

        //Metadata references of the syntax check, by assembly location
        static readonly ConcurrentDictionary<string, MetadataReference> _checkReferences = new(StringComparer.OrdinalIgnoreCase);

        //Warnings raised by the engine or the references, not by the script (CS0105: using already added by default)
        static readonly HashSet<string> _ignoredWarnings = new() { "CS0105", "CS1701", "CS1702", "CS1998" };

        /// <summary>
        /// Compile 'script' for a syntax check only: nothing is cached or persisted.
        /// A compilation failure throws the same TemplateCompilationException as Compile.
        /// On success, returns the compiler warnings located in the script and the generated C# code (to map RazorEngineCompilerError.Line).
        /// RazorEngineCore drops the diagnostics of a successful compilation, so the generated code is analyzed again with Roslyn (no emit).
        /// </summary>
        public static List<RazorEngine.Templating.RazorEngineCompilerError> CheckSyntax(string script, out string generatedCode)
        {
            generatedCode = "";
            var result = new List<RazorEngine.Templating.RazorEngineCompilerError>();
            if (string.IsNullOrEmpty(script)) return result;

            RazorHelper.LoadRazorAssemblies();
            IRazorEngineCompiledTemplate<SealCoreTemplateBase> compiled;
            int headerLines = 0;
            try
            {
                compiled = NoSyncContext(() => _engine.Compile<SealCoreTemplateBase>(script, b =>
                {
                    headerLines = ConfigureBuilder(b);
                    //Keeps the generated code in the compiled template
                    b.IncludeDebuggingInfo();
                }));
            }
            catch (RazorEngineCompilationException ex)
            {
                throw ToTemplateCompilationException(ex, headerLines);
            }

            try
            {
                //The generated code is only exposed through the saved meta data
                using var stream = new MemoryStream();
                NoSyncContext<object>(() => { compiled.SaveToStream(stream); return null; });
                stream.Position = 0;
                var meta = NoSyncContext(() => RazorEngineCompiledTemplateMeta.Read(stream).GetAwaiter().GetResult());
                if (string.IsNullOrEmpty(meta?.GeneratedSourceCode)) return result;

                var references = new List<MetadataReference>();
                foreach (var a in CurrentAssemblies())
                {
                    try { references.Add(_checkReferences.GetOrAdd(a.Location, loc => MetadataReference.CreateFromFile(loc))); } catch { }
                }
                var compilation = CSharpCompilation.Create(
                    "SyntaxCheck",
                    new[] { CSharpSyntaxTree.ParseText(meta.GeneratedSourceCode) },
                    references,
                    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

                foreach (var d in compilation.GetDiagnostics())
                {
                    if (d.Severity != DiagnosticSeverity.Warning || _ignoredWarnings.Contains(d.Id)) continue;
                    //Only the warnings located in the script (code under a #line pragma)
                    if (!d.Location.GetMappedLineSpan().HasMappedPath) continue;
                    result.Add(ToCompilerError(d, headerLines));
                }
                generatedCode = meta.GeneratedSourceCode;
            }
            catch
            {
                //Warnings are a bonus: the syntax is valid
                result.Clear();
            }
            return result;
        }

        /// <summary>
        /// Run the compiled template cached under 'key' with the given model and ViewBag, and return the rendered result
        /// </summary>
        public static string Run(string key, object model, object viewBag = null)
        {
            if (!_cache.TryGetValue(key, out var t))
                throw new ArgumentException($"No template could be resolved with name '{key}'. The partial must be compiled before it is included.");
            var result = NoSyncContext(() => t.Run(i => { i.Model = model; i.ViewBag = viewBag; }));
            return result ?? "";
        }

        /// <summary>
        /// Convert a Roslyn diagnostic. 'headerLines' is the number of directive lines RazorEngineCore prepended to the template (0 if unknown).
        /// </summary>
        static RazorEngine.Templating.RazorEngineCompilerError ToCompilerError(Diagnostic d, int headerLines)
        {
            // Line/Column: position in the generated C# code (CompilationData.SourceCode)
            var span = d.Location.GetLineSpan();
            // TemplateLine: position in the Razor template, resolved by Roslyn through the #line pragmas
            // of the generated code, minus the directives prepended by RazorEngineCore
            int templateLine = 0;
            if (headerLines > 0)
            {
                var mapped = d.Location.GetMappedLineSpan();
                if (mapped.IsValid && mapped.HasMappedPath) templateLine = Math.Max(0, mapped.StartLinePosition.Line + 1 - headerLines);
            }
            return new RazorEngine.Templating.RazorEngineCompilerError(
                d.GetMessage(),
                span.Path ?? "",
                span.StartLinePosition.Line + 1,
                span.StartLinePosition.Character + 1,
                d.Id,
                d.Severity != DiagnosticSeverity.Error,
                templateLine);
        }

        /// <summary>
        /// Map a RazorEngineCore compilation failure onto the fork's TemplateCompilationException so that
        /// every existing catch site (Helper.GetExceptionMessage, ReportView, SecurityProvider, user scripts, ...) keeps working.
        /// 'headerLines' is the number of directive lines RazorEngineCore prepended to the template (0 if unknown):
        /// it is used to map the error back to a line of the script given to Compile (RazorEngineCompilerError.TemplateLine).
        /// </summary>
        static Exception ToTemplateCompilationException(RazorEngineCompilationException ex, int headerLines)
        {
            try
            {
                //errors first: the message of the exception is the first diagnostic, a warning would hide the error
                var errors = (ex.Errors ?? new List<Diagnostic>())
                    .OrderBy(d => d.Severity == DiagnosticSeverity.Error ? 0 : 1)
                    .Select(d => ToCompilerError(d, headerLines))
                    .ToList();
                if (errors.Count == 0)
                    errors.Add(new RazorEngine.Templating.RazorEngineCompilerError(ex.Message, "", 0, 0, "", false));

                return new RazorEngine.Templating.TemplateCompilationException(
                    errors,
                    new RazorEngine.Compilation.CompilationData(ex.GeneratedCode, null),
                    null);
            }
            catch
            {
                return ex; // worst case: surface the original
            }
        }
    }
}
