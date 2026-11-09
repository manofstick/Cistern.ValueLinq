namespace Cistern.ValueLinq.Generators;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

// a filler or chain builder is held through Erase.Ref and called through ref readonly, which copies a struct that is
// not readonly before each call, so what the call writes to it is lost
static class ReadOnlyChainParts
{
    private static readonly string[] Erased = ["Cistern.ValueLinq.IPushFiller`1", "Cistern.ValueLinq.Chain.IChainBuilder`2"];

    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        var mutableParts =
            context
            .SyntaxProvider
            .CreateSyntaxProvider(hasBaseList, Read)
            .Collect();

        context.RegisterSourceOutput(mutableParts, Report);

        static bool hasBaseList(SyntaxNode node, CancellationToken cancellationToken) => node is StructDeclarationSyntax { BaseList: not null };
    }

    // an exception escaping a generator drops everything it generates, so it is reported at the declaration instead
    private static (string Name, string Message, Location At, DiagnosticDescriptor Descriptor)? Read(GeneratorSyntaxContext target, CancellationToken cancellationToken)
    {
        var declaration =
            (StructDeclarationSyntax)target.Node;

        try
        {
            var mutable =
                ReadMutable(declaration, target.SemanticModel, cancellationToken);

            return mutable;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var location =
                declaration
                .Identifier
                .GetLocation();

            var message =
                GeneratedSource.FaultMessage(declaration.Identifier.ValueText, exception);

            (string Name, string Message, Location At, DiagnosticDescriptor Descriptor) faulted =
                ($"{location}", message, location, GeneratedSource.Thrown);

            return faulted;
        }
    }

    private static (string Name, string Message, Location At, DiagnosticDescriptor Descriptor)? ReadMutable(StructDeclarationSyntax declaration, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var declared =
            semanticModel.GetDeclaredSymbol(declaration, cancellationToken);
        if (declared is not INamedTypeSymbol { IsReadOnly: false } part)
            return null;

        var erased =
            Erased
            .Select(metadataName => Types.Find(part, metadataName))
            .FirstOrDefault(found => found is not null);
        if (erased is null)
            return null;

        var name =
            part.ToDisplayString();

        var message = $"{part.Name} is an {erased.Name}, held through Erase.Ref and called through ref readonly, so is declared readonly";

        var location =
            declaration
            .Identifier
            .GetLocation();

        (string Name, string Message, Location At, DiagnosticDescriptor Descriptor) mutable =
            (name, message, location, GeneratedSource.Shape);

        return mutable;
    }

    // a partial struct is reported once, at the first of its declarations with a base list
    private static void Report(SourceProductionContext output, ImmutableArray<(string Name, string Message, Location At, DiagnosticDescriptor Descriptor)?> parts)
    {
        var reported =
            new HashSet<string>();

        foreach (var maybePart in parts)
        {
            if (maybePart is not {} part
                || !reported.Add(part.Name))
            {
                continue;
            }

            var diagnostic =
                Diagnostic.Create(part.Descriptor, part.At, part.Message);

            output.ReportDiagnostic(diagnostic);
        }
    }
}
