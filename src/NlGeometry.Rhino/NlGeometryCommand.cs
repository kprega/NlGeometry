using NlGeometry.Core;
using NlGeometry.Core.Llm;
using NlGeometry.Core.Pipeline;
using NlGeometry.Rhino.Placement;
using Rhino;
using Rhino.Commands;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace NlGeometry.Rhino;

[Guid("8f2b1a3e-4d5c-4a6b-9e7f-1a2b3c4d5e6f")]
public sealed class NlGeometryCommand : Command
{
    public NlGeometryCommand()
    {
        Instance = this;
    }

    public static NlGeometryCommand Instance { get; private set; } = null!;

    public override string EnglishName => "NLGeometry";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        string prompt = string.Empty;
        // Fully qualified via global:: because this project's own namespace ("NlGeometry.Rhino")
        // shadows the global "Rhino" namespace for name lookups from within it (see the same note
        // in RhinoConversions.cs) -- "Rhino.Input..." here would otherwise resolve "Rhino" back to
        // this project rather than RhinoCommon and fail with CS0234.
        Result getStringResult = global::Rhino.Input.RhinoGet.GetString("Describe the geometry to create", false, ref prompt);
        if (getStringResult != Result.Success)
        {
            return getStringResult;
        }

        if (string.IsNullOrWhiteSpace(prompt))
        {
            RhinoApp.WriteLine("NLGeometry: no prompt entered.");
            return Result.Cancel;
        }

        string? assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string fixturesDirectory = Path.Combine(assemblyDirectory ?? Environment.CurrentDirectory, "fixtures");

        // Everything that can throw -- fixture loading (missing/unreadable fixtures directory,
        // malformed fixture file) and the pipeline run itself -- stays inside this one try/catch,
        // so any failure here reports through RhinoApp.WriteLine and a failure Result instead of
        // escaping as an unhandled exception.
        Result<PipelineOutcome> outcome;
        try
        {
            var client = new FixtureLlmClient(fixturesDirectory);
            var pipeline = new NlPipeline(client);
            outcome = pipeline.RunAsync(prompt).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            RhinoApp.WriteLine($"NLGeometry: unexpected failure - {ex.Message}");
            return Result.Failure;
        }

        if (!outcome.IsSuccess)
        {
            RhinoApp.WriteLine("NLGeometry: request rejected.");
            foreach (Diagnostic diagnostic in outcome.Diagnostics)
            {
                RhinoApp.WriteLine(FormatDiagnostic(diagnostic));
            }
            return Result.Failure;
        }

        foreach (Diagnostic diagnostic in outcome.Diagnostics)
        {
            if (diagnostic.Severity == DiagnosticSeverity.Warning)
            {
                RhinoApp.WriteLine($"Warning: {diagnostic.Message}");
            }
        }

        PipelineOutcome pipelineOutcome = outcome.Value;
        if (pipelineOutcome.UsedRepair)
        {
            RhinoApp.WriteLine("Note: the response was repaired on retry.");
        }

        // GeometryBuilder talks to RhinoCommon directly (layers, groups, object adds); any
        // failure there (e.g. a RhinoCommon call rejecting geometry) is reported the same way
        // as a pipeline failure rather than escaping as an unhandled exception.
        try
        {
            GeometryBuilder.Build(doc, pipelineOutcome.Scene, SlugOf(prompt));
        }
        catch (Exception ex)
        {
            RhinoApp.WriteLine($"NLGeometry: unexpected failure - {ex.Message}");
            return Result.Failure;
        }

        return Result.Success;
    }

    private static string FormatDiagnostic(Diagnostic diagnostic)
    {
        string location = diagnostic.Span is { } span ? $"{span.StartLine}:{span.StartCol}" : "?:?";
        return $"  {diagnostic.Code} [{diagnostic.Severity}] {location} - {diagnostic.Message}";
    }

    private static string SlugOf(string prompt)
    {
        var builder = new StringBuilder();
        bool lastWasDash = false;
        foreach (char c in prompt.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        string slug = builder.ToString().Trim('-');
        if (slug.Length == 0)
        {
            slug = "scene";
        }

        return slug.Length > 40 ? slug.Substring(0, 40) : slug;
    }
}
