namespace Cistern.ValueLinq.Generators;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using static Cistern.ValueLinq.Generators.TextHelper;

sealed class ChainBuilderModel
{
    public string EnumeratorName = "";
    public List<string> EnumeratorParameters = new();
    public string NodeType = "";                    // the node the enumerator enumerates, in the enumerator's parameters
    public string SourceNode = "";
    public string SourceEnumerator = "";
    public string SourceField = "";
    public string In = "";
    public string Out = "";
    public string BuilderName = "";
    public List<string> BuilderParameters = new();  // the enumerator's other parameters, then TBuilt and TBuilder
    public string BuilderConstraints = "";
    public List<(string Type, string Name, bool ByRef)> Fields = new();    // a struct configuration is held by ref readonly
    public string NodeOverTNode = "";
    public string EnumeratorOverTNode = "";
    public bool WritesRebuildChanges;               // the enumerator writes RebuildChanges and PreferRebuilt
    public bool DeclaresBuilder;                    // the operator's class declares a partial ChainBuilder
    public bool WritesBuild;                        // and it writes Build, in place of BuildDefault
}

// a single-source pull enumerator's pass-through Rebuild, and the builder it hands its source, which rebuilds
// the node over whatever node comes back up from the node's fields other than its source
static class ChainBuilder
{
    // the pass-through alone, for an enumerator that writes its own Rebuild
    public static void EmitRebuildChanges(StringBuilder source, ChainBuilderModel model)
    {
        var enumeratorArguments =
            string.Join(", ", model.EnumeratorParameters);

        source.Append($$"""

                partial struct {{model.EnumeratorName}}<{{enumeratorArguments}}>
                {
                    static bool IPullEnumerator<{{model.Out}}>.RebuildChanges => {{model.SourceEnumerator}}.RebuildChanges;

                    static bool IPullEnumerator<{{model.Out}}>.PreferRebuilt => {{model.SourceEnumerator}}.PreferRebuilt;
                }

            """);
    }

    public static void EmitRebuild(StringBuilder source, ChainBuilderModel model)
    {
        var builderArguments =
            string.Join(", ", model.BuilderParameters);

        var builder =
            $"{model.BuilderName}<{builderArguments}>";

        var enumeratorArguments = 
            string.Join(", ", model.EnumeratorParameters);

        var ownFields =
            model
            .Fields
            .Select(readOwnField);

        var ownFieldArguments = string.Join("", ownFields);

        source.Append($$"""

                partial struct {{model.EnumeratorName}}<{{enumeratorArguments}}>
                {

            """);

        if (!model.WritesRebuildChanges)
        {
            source.Append($$"""
                        static bool IPullEnumerator<{{model.Out}}>.RebuildChanges => {{model.SourceEnumerator}}.RebuildChanges;

                        static bool IPullEnumerator<{{model.Out}}>.PreferRebuilt => {{model.SourceEnumerator}}.PreferRebuilt;


                """);
        }

        source.Append($$"""
                    static TBuilt IPullEnumerator<{{model.Out}}>.Rebuild<TOwnNode, TBuilt, TBuilder>(in TOwnNode node, in TBuilder builder)
                    {
                        ref readonly var own = ref global::Cistern.ValueLinq.Chain.ChainBuilder.As<TOwnNode, {{model.NodeType}}>(in node);
                        var above = new {{builder}}({{ownFieldArguments}}in builder);
                        return {{model.SourceEnumerator}}.Rebuild<{{model.SourceNode}}, TBuilt, {{builder}}>(in own.{{model.SourceField}}, in above);
                    }
                }

            """);

        static string readOwnField((string Type, string Name, bool ByRef) field)
        {
            var modifier = Modifier(field.ByRef);
            var read = $"{modifier}own.{field.Name}, ";
            return read;
        }
    }

    // an operator's builder, rebuilding the node over whatever comes back up; where the operator's class declares a
    // partial ChainBuilder of its own, its fields are split across the two declarations
    public static void EmitBuilder(StringBuilder source, ChainBuilderModel model)
    {
        var builderArguments =
            string.Join(", ", model.BuilderParameters);

        source.Append(NewLine);

        if (model.DeclaresBuilder)
            source.Append($"    [global::System.Runtime.InteropServices.StructLayout(global::System.Runtime.InteropServices.LayoutKind.Auto)]{NewLine}");

        source.Append($$"""
                internal readonly ref partial struct {{model.BuilderName}}<{{builderArguments}}>
                    : IChainBuilder<{{model.In}}, TBuilt>{{model.BuilderConstraints}}
                    where TBuilder : IChainBuilder<{{model.Out}}, TBuilt>, allows ref struct
                {

            """);

        foreach (var (type, name, byRef) in model.Fields)
        {
            var modifier =
                byRef
                    ? "ref readonly "
                    : "";

            source.Append($"        private readonly {modifier}{type} {name};{NewLine}");
        }

        EmitConstruction(source, model.BuilderName, model.Fields);

        var sourceAssignment =
            $"{model.SourceField} = node";

        var fieldAssignments =
            model
            .Fields
            .Select(assignField);

        var assignments =
            new[] { sourceAssignment }
            .Concat(fieldAssignments);

        var initializerBody = string.Join(", ", assignments);

        source.Append($$"""

                    private TBuilt BuildDefault<TNode, TEnumerator>(in TNode node)
                        where TNode : INode<{{model.In}}>
                        where TEnumerator : struct, IPullEnumerator<{{model.In}}>, INodeEnumerator<TNode, TEnumerator>
                        => GetBuilder().Build<{{model.NodeOverTNode}}, {{model.EnumeratorOverTNode}}>(new {{model.NodeOverTNode}} { {{initializerBody}} });

            """);

        if (!model.WritesBuild)
        {
            source.Append($$"""

                        TBuilt IChainBuilder<{{model.In}}, TBuilt>.Build<TNode, TEnumerator>(in TNode node)
                            => BuildDefault<TNode, TEnumerator>(in node);

                """);
        }

        source.Append("""
                }

            """);

        static string assignField((string Type, string Name, bool ByRef) field)
        {
            var assignment =
                $"{field.Name} = {field.Name}";

            return assignment;
        }
    }

    // a hand-written [ChainBuilder]: the builder it builds into, its constructor and GetBuilder, beside the fields and
    // Build it declares
    public static GeneratedSource Generate(INamedTypeSymbol builder)
    {
        var hintName =
            Types.HintName(builder, "ChainBuilder");

        if (!IsPartial(builder))
        {
            var message = $"{builder.Name} is not partial, so _builder and its constructor cannot be written beside it";
            var notPartial = GeneratedSource.Error(hintName, message, builder);

            return notPartial;
        }

        if (Types.Find(builder, "Cistern.ValueLinq.Chain.IChainBuilder`2") is null)
        {
            var message = $"{builder.Name} is not an IChainBuilder<T, TBuilt>";
            var notBuilder = GeneratedSource.Error(hintName, message, builder);

            return notBuilder;
        }

        var buildsInto =
            builder
            .TypeParameters
            .Any(typeParameter => typeParameter.Name == "TBuilder");
        if (!buildsInto)
        {
            var message = $"{builder.Name} has no TBuilder, the builder it builds into";
            var noBuilder = GeneratedSource.Error(hintName, message, builder);

            return noBuilder;
        }

        if (Types.InstanceFields(builder).Any(field => field.Name == "_builder"))
        {
            var message = $"{builder.Name} declares _builder, which is written here";
            var declaresBuilder = GeneratedSource.Error(hintName, message, builder);

            return declaresBuilder;
        }

        var writesConstructor =
            builder
            .InstanceConstructors
            .Any(constructor => constructor is { IsImplicitlyDeclared: false, Parameters.Length: > 0 });
        if (writesConstructor)
        {
            var message = $"{builder.Name} declares a constructor, which is written here from its fields";
            var declaresConstructor = GeneratedSource.Error(hintName, message, builder);

            return declaresConstructor;
        }

        var containers =
            ImmutableArray.CreateBuilder<INamedTypeSymbol>();

        for (var outer = builder.ContainingType; outer is not null; outer = outer.ContainingType)
            containers.Insert(0, outer);

        var genericContainer =
            containers.FirstOrDefault(container => container.Arity > 0);
        if (genericContainer is not null)
        {
            var message = $"{builder.Name} is nested in the generic {genericContainer.Name}";
            var nestedInGeneric = GeneratedSource.Error(hintName, message, builder);

            return nestedInGeneric;
        }

        var fields =
            Types
            .InstanceFields(builder)
            .Select(describeField)
            .ToList();

        var namespaceName =
            builder
            .ContainingNamespace
            .ToDisplayString();

        var header =
            Generated.Header(namespaceName);

        var builderParameters =
            builder
            .TypeParameters
            .Select(typeParameter => typeParameter.Name);

        var builderArguments =
            string.Join(", ", builderParameters);

        var source =
            new StringBuilder(header);

        foreach (var container in containers)
        {
            var modifier =
                container.IsStatic
                    ? "static "
                    : "";

            source.Append($"{NewLine}{modifier}partial class {container.Name}{NewLine}{{");
        }

        source.Append($$"""

                // its fields are split between this declaration and the hand-written one, so their order is the runtime's to choose
                [global::System.Runtime.InteropServices.StructLayout(global::System.Runtime.InteropServices.LayoutKind.Auto)]
                readonly ref partial struct {{builder.Name}}<{{builderArguments}}>
                {

            """);

        EmitConstruction(source, builder.Name, fields);

        source.Append("""
                }

            """);

        foreach (var _ in containers)
            source.Append($"}}{NewLine}");

        var generated =
            new GeneratedSource(hintName, $"{source}");

        return generated;

        static (string Type, string Name, bool ByRef) describeField(IFieldSymbol field)
        {
            var type =
                Types.Name(field.Type);

            bool byRef =
                field.RefKind != RefKind.None;

            (string Type, string Name, bool ByRef) described =
                (type, field.Name, byRef);

            return described;
        }
    }

    // the builder above held by an erased ref, the constructor taking each field in declaration order and then that
    // builder, and the builder read back
    private static void EmitConstruction(StringBuilder source, string builderName, IReadOnlyList<(string Type, string Name, bool ByRef)> fields)
    {
        var declaredFields =
            fields.Select(declareField);

        var constructorParameters = string.Join("", declaredFields);

        source.Append($$"""
                    private readonly ref readonly ErasedRef _builder;

                    public {{builderName}}({{constructorParameters}}in TBuilder builder)
                    {

            """);

        foreach (var (_, name, byRef) in fields)
        {
            var parameter = Parameter(name);

            var modifier =
                byRef
                    ? "ref "
                    : "";

            source.Append($"            this.{name} = {modifier}{parameter};{NewLine}");
        }

        source.Append("""
                        _builder = ref Erase.Ref(in builder);
                    }

                    private ref readonly TBuilder GetBuilder() => ref Erase.Deref<TBuilder>(in _builder);

            """);

        static string declareField((string Type, string Name, bool ByRef) field)
        {
            var parameter = Parameter(field.Name);

            var modifier = Modifier(field.ByRef);

            var declared =
                $"{modifier}{field.Type} {parameter}, ";

            return declared;
        }
    }

    public static bool IsPartial(INamedTypeSymbol type)
    {
        var isPartial =
            type
            .DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<StructDeclarationSyntax>()
            .Any(declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

        return isPartial;
    }

    private static string Parameter(string fieldName) => fieldName.TrimStart('_');

    private static string Modifier(bool byRef) => byRef ? "in " : "";
}
