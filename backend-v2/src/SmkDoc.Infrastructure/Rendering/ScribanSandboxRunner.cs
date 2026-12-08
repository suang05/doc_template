using System.Collections;
using Scriban;
using Scriban.Parsing;
using Scriban.Syntax;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Rendering;

internal static class ScribanSandboxRunner
{
    public const int MaxLoopIterations = 10_000;
    private static readonly LexerOptions ScriptOnlyLexerOptions = new() { Mode = ScriptMode.ScriptOnly };

    public static TemplateContext CreateContext(BoundDataContext boundData, RenderProfileDto profile)
    {
        var root = ScribanUniversalFunctions.CreateRootScriptObject(
            boundData.RootVariables,
            boundData.Datasets,
            profile.DefaultLocale,
            profile.DefaultTimeZone);

        var context = new TemplateContext
        {
            LoopLimit = 10_000,
            RecursiveLimit = 64,
            StrictVariables = boundData.StrictVariables,
            MemberRenamer = member => member.Name,
        };
        context.PushGlobal(root);
        return context;
    }

    public static string RenderText(string templateText, TemplateContext context, bool isPreviewMode)
    {
        var normalized = ThaiTextNormalizer.NormalizeToNfc(templateText);
        var parsed = Template.Parse(normalized);
        if (parsed.HasErrors)
        {
            var msg = string.Join("; ", parsed.Messages.Select(m => m.Message));
            throw new DomainValidationException($"Template syntax error: {msg}", ErrorCodes.ValidationFailed);
        }

        try
        {
            return ThaiTextNormalizer.NormalizeToNfc(parsed.Render(context));
        }
        catch (ScriptRuntimeException ex)
        {
            var code = isPreviewMode && IsUndefinedVariableError(ex)
                ? ErrorCodes.UndefinedVariableInPreview
                : ErrorCodes.ValidationFailed;
            throw new DomainValidationException(ex.Message, code);
        }
    }

    public static object? EvaluateExpression(string expressionText, TemplateContext context, bool isPreviewMode)
    {
        var normalized = ThaiTextNormalizer.NormalizeToNfc(expressionText);
        var parsed = Template.Parse(normalized, lexerOptions: ScriptOnlyLexerOptions);
        if (parsed.HasErrors)
        {
            var msg = string.Join("; ", parsed.Messages.Select(m => m.Message));
            throw new DomainValidationException($"Template expression error: {msg}", ErrorCodes.ValidationFailed);
        }

        try
        {
            return parsed.Evaluate(context);
        }
        catch (ScriptRuntimeException ex)
        {
            var code = isPreviewMode && IsUndefinedVariableError(ex)
                ? ErrorCodes.UndefinedVariableInPreview
                : ErrorCodes.ValidationFailed;
            throw new DomainValidationException(ex.Message, code);
        }
    }

    public static List<object?> EvaluateBoundedCollection(string expressionText, TemplateContext context, bool isPreviewMode)
    {
        var val = EvaluateExpression(expressionText, context, isPreviewMode);
        if (val is not IEnumerable enumerable || val is string)
        {
            return [];
        }

        var items = new List<object?>();
        foreach (var entry in enumerable)
        {
            if (items.Count >= MaxLoopIterations)
            {
                throw new DomainValidationException(
                    $"Template loop exceeds the maximum iteration limit of {MaxLoopIterations}.",
                    ErrorCodes.ValidationFailed);
            }

            items.Add(entry);
        }

        return items;
    }

    private static bool IsUndefinedVariableError(ScriptRuntimeException ex) =>
        ex.Message.Contains("was not found", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("not defined", StringComparison.OrdinalIgnoreCase);
}
