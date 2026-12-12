namespace DocsDriftGates.Surface;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Extracts the public API of C# sources from syntax alone: public types, and their public and protected
/// members (every member of an interface). Partial parts and overloads share an id.
/// </summary>
internal static class CSharpSurface
{
    private static readonly CSharpParseOptions ParseOptions =
        new(LanguageVersion.Preview, DocumentationMode.Parse);

    /// <summary>Extracts the surface of the files matching <c>csharp.sources</c>.</summary>
    /// <param name="root">The folder the gates run in.</param>
    /// <param name="config">The resolved config.</param>
    public static ApiSurface Extract(string root, GatesConfig config)
    {
        var declarations = new List<ApiDeclaration>();
        var containers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Globs.FindFiles(root, config.CSharpSources, config.CSharpExclude))
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, file)), ParseOptions, file);
            new Walker(file, declarations, containers).Visit(tree.GetCompilationUnitRoot());
        }
        declarations.Sort((a, b) =>
            string.CompareOrdinal(a.Id, b.Id) is var byId and not 0 ? byId
            : string.CompareOrdinal(a.File, b.File) is var byFile and not 0 ? byFile
            : a.Line - b.Line);
        return new ApiSurface(declarations, [.. containers], []);
    }

    private static string Modifiers(SyntaxTokenList modifiers) =>
        string.Join(' ', modifiers.Where(m => !m.IsKind(SyntaxKind.PartialKeyword)).Select(m => m.Text));

    private static DocumentationCommentTriviaSyntax? DocOf(SyntaxNode node) =>
        node.GetLeadingTrivia()
            .Where(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
            .Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .LastOrDefault();

    private static string ElementName(XmlNodeSyntax node) => node switch
    {
        XmlElementSyntax e => e.StartTag.Name.LocalName.ValueText,
        XmlEmptyElementSyntax e => e.Name.LocalName.ValueText,
        _ => "",
    };

    private static SyntaxList<XmlAttributeSyntax> Attributes(XmlNodeSyntax node) => node switch
    {
        XmlElementSyntax e => e.StartTag.Attributes,
        XmlEmptyElementSyntax e => e.Attributes,
        _ => default,
    };

    private sealed class Walker(string file, List<ApiDeclaration> declarations, SortedSet<string> containers)
    {
        public void Visit(CompilationUnitSyntax unit) => Members(unit.Members, "", null);

        private void Members(SyntaxList<MemberDeclarationSyntax> members, string ns, BaseTypeDeclarationSyntax? owner)
        {
            foreach (var member in members)
            {
                switch (member)
                {
                    case BaseNamespaceDeclarationSyntax nsDecl:
                        var name = ns.Length > 0 ? $"{ns}.{nsDecl.Name}" : nsDecl.Name.ToString();
                        containers.Add(name);
                        Members(nsDecl.Members, name, null);
                        break;
                    case BaseTypeDeclarationSyntax type when owner is null ? type.Modifiers.Any(SyntaxKind.PublicKeyword) : IsVisibleMember(type, owner):
                        Type(type, ns);
                        break;
                    case DelegateDeclarationSyntax del when owner is null ? del.Modifiers.Any(SyntaxKind.PublicKeyword) : IsVisibleMember(del, owner):
                        Add(del, Join(ns, del.Identifier.ValueText), "delegate", del.Identifier,
                            $"{Modifiers(del.Modifiers)} delegate {del.ReturnType} {del.Identifier}{del.TypeParameterList}{del.ParameterList}",
                            Params(del.ParameterList));
                        break;
                    default:
                        break;
                }
            }
        }

        private static string Join(string prefix, string name) => prefix.Length > 0 ? $"{prefix}.{name}" : name;

        private static bool IsVisibleMember(MemberDeclarationSyntax member, BaseTypeDeclarationSyntax owner)
        {
            var mods = member.Modifiers;
            if (owner is InterfaceDeclarationSyntax)
            {
                return !mods.Any(SyntaxKind.PrivateKeyword);
            }
            if (mods.Any(SyntaxKind.PrivateKeyword))
            {
                return false;
            }
            return mods.Any(SyntaxKind.PublicKeyword) || mods.Any(SyntaxKind.ProtectedKeyword);
        }

        private static List<string?> Params(BaseParameterListSyntax? list) =>
            list is null ? [] : [.. list.Parameters.Select(p => (string?)p.Identifier.ValueText)];

        private void Type(BaseTypeDeclarationSyntax type, string ns)
        {
            var id = Join(ns, type.Identifier.ValueText);
            var keyword = type switch
            {
                RecordDeclarationSyntax r => r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "record struct" : "record",
                TypeDeclarationSyntax t => t.Keyword.Text,
                EnumDeclarationSyntax => "enum",
                _ => "type",
            };
            var typeDecl = type as TypeDeclarationSyntax;
            var signature = $"{Modifiers(type.Modifiers)} {keyword} {type.Identifier}{typeDecl?.TypeParameterList}{typeDecl?.ParameterList}{type.BaseList}"
                + (typeDecl is null ? "" : string.Concat(typeDecl.ConstraintClauses.Select(c => $" {c}")));
            Add(type, id, keyword, type.Identifier, signature);
            if (typeDecl?.ParameterList is { } primary)
            {
                Add(type, $"{id}.#ctor", "constructor", type.Identifier, $"{type.Identifier}{primary}", Params(primary), requiresDoc: false);
            }
            if (type is EnumDeclarationSyntax enumDecl)
            {
                foreach (var member in enumDecl.Members)
                {
                    Add(member, $"{id}.{member.Identifier.ValueText}", "enum member", member.Identifier,
                        $"{member.Identifier}{(member.EqualsValue is null ? "" : $" {member.EqualsValue}")}");
                }
                return;
            }
            foreach (var member in typeDecl!.Members)
            {
                if (!IsVisibleMember(member, type) || (member.Modifiers.Any(SyntaxKind.OverrideKeyword) && DocOf(member) is null))
                {
                    continue;
                }
                var mods = Modifiers(member.Modifiers);
                switch (member)
                {
                    case BaseTypeDeclarationSyntax nested:
                        Type(nested, id);
                        break;
                    case DelegateDeclarationSyntax del:
                        Add(del, $"{id}.{del.Identifier.ValueText}", "delegate", del.Identifier,
                            $"{mods} delegate {del.ReturnType} {del.Identifier}{del.TypeParameterList}{del.ParameterList}", Params(del.ParameterList));
                        break;
                    case MethodDeclarationSyntax method when method.ExplicitInterfaceSpecifier is null:
                        Add(method, $"{id}.{method.Identifier.ValueText}", "method", method.Identifier,
                            $"{mods} {method.ReturnType} {method.Identifier}{method.TypeParameterList}{method.ParameterList}"
                            + string.Concat(method.ConstraintClauses.Select(c => $" {c}")), Params(method.ParameterList));
                        break;
                    case ConstructorDeclarationSyntax ctor:
                        var own = DocOf(ctor) is not null;
                        Add(ctor, $"{id}.#ctor", "constructor", ctor.Identifier, $"{mods} {ctor.Identifier}{ctor.ParameterList}",
                            Params(ctor.ParameterList), requiresDoc: false, docFrom: own ? ctor : type);
                        break;
                    case PropertyDeclarationSyntax property when property.ExplicitInterfaceSpecifier is null:
                        Add(property, $"{id}.{property.Identifier.ValueText}", "property", property.Identifier,
                            $"{mods} {property.Type} {property.Identifier} {Accessors(property.AccessorList)}");
                        break;
                    case IndexerDeclarationSyntax indexer when indexer.ExplicitInterfaceSpecifier is null:
                        Add(indexer, $"{id}.this[]", "indexer", indexer.ThisKeyword,
                            $"{mods} {indexer.Type} this{indexer.ParameterList} {Accessors(indexer.AccessorList)}", Params(indexer.ParameterList));
                        break;
                    case FieldDeclarationSyntax field:
                        foreach (var variable in field.Declaration.Variables)
                        {
                            var value = field.Modifiers.Any(SyntaxKind.ConstKeyword) && variable.Initializer is not null ? $" {variable.Initializer}" : "";
                            Add(field, $"{id}.{variable.Identifier.ValueText}", "field", variable.Identifier,
                                $"{mods} {field.Declaration.Type} {variable.Identifier}{value}");
                        }
                        break;
                    case EventFieldDeclarationSyntax eventField:
                        foreach (var variable in eventField.Declaration.Variables)
                        {
                            Add(eventField, $"{id}.{variable.Identifier.ValueText}", "event", variable.Identifier,
                                $"{mods} event {eventField.Declaration.Type} {variable.Identifier}");
                        }
                        break;
                    case EventDeclarationSyntax eventDecl when eventDecl.ExplicitInterfaceSpecifier is null:
                        Add(eventDecl, $"{id}.{eventDecl.Identifier.ValueText}", "event", eventDecl.Identifier,
                            $"{mods} event {eventDecl.Type} {eventDecl.Identifier}");
                        break;
                    case OperatorDeclarationSyntax op:
                        Add(op, $"{id}.operator {op.OperatorToken.Text}", "operator", op.OperatorToken,
                            $"{mods} {op.ReturnType} operator {op.OperatorToken.Text}{op.ParameterList}", Params(op.ParameterList));
                        break;
                    default:
                        break;
                }
            }
        }

        private static string Accessors(AccessorListSyntax? list) =>
            list is null
                ? "{ get; }"
                : "{ " + string.Join(" ", list.Accessors.Select(a => $"{Modifiers(a.Modifiers)} {a.Keyword.Text};".TrimStart())) + " }";

        private void Add(
            SyntaxNode node,
            string id,
            string kind,
            SyntaxToken name,
            string signature,
            IReadOnlyList<string?>? parameters = null,
            bool requiresDoc = true,
            SyntaxNode? docFrom = null)
        {
            var doc = DocOf(docFrom ?? node);
            var docParams = new List<DocParam>();
            var references = new List<DocReference>();
            var inherits = false;
            var documented = false;
            if (doc is not null)
            {
                documented = doc.Content.Any(c => c is not XmlTextSyntax || c.ToString().Trim('/', ' ', '\n', '\r', '\t', '*').Length > 0);
                foreach (var element in doc.DescendantNodes().OfType<XmlNodeSyntax>())
                {
                    var elementName = ElementName(element);
                    if (elementName == "inheritdoc")
                    {
                        inherits = true;
                    }
                    foreach (var attribute in Attributes(element))
                    {
                        var line = attribute.GetLocation().GetLineSpan().StartLinePosition;
                        if (elementName == "param" && attribute is XmlNameAttributeSyntax nameAttribute)
                        {
                            docParams.Add(new DocParam(nameAttribute.Identifier.Identifier.ValueText, line.Line + 1));
                        }
                        else if (attribute is XmlCrefAttributeSyntax cref)
                        {
                            references.Add(new DocReference(cref.Cref.ToString(), line.Line + 1, line.Character + 1));
                        }
                    }
                }
            }
            var at = name.GetLocation().GetLineSpan().StartLinePosition;
            declarations.Add(new ApiDeclaration
            {
                Id = id,
                Kind = kind,
                Signature = SurfaceModel.NormalizeSignature(signature),
                Doc = documented ? SurfaceModel.NormalizeDoc(doc!.ToFullString().Replace("///", " ", StringComparison.Ordinal)) : null,
                File = file,
                Line = at.Line + 1,
                Column = at.Character + 1,
                RequiresDoc = requiresDoc,
                Params = parameters,
                DocParams = docParams,
                InheritsDoc = inherits,
                References = references,
            });
        }
    }
}
