using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace UiAudit
{
    // 仅筛选需要人工核对的显示路径，不改源码，也不执行被扫描的代码。
    public static class VisibleEnglish
    {
        public class Hit
        {
            public int Line { get; set; }
            public string Source { get; set; }
            public string Key { get; set; }
            public string Text { get; set; }
        }

        static readonly Regex Fields = new Regex(
            @"^(?:Text|Hint|ToolTipText|Title|Message|Caption|Description|Notice|Label|Prompt|HeaderText|ToolTip|ChatText|HelpText|DisplayName|Watermark|Sender|Items)$",
            RegexOptions.IgnoreCase);
        static readonly Regex DisplayMethods = new Regex(@"(?:DisplayName|Label|Caption|Hint|ToolTip|Message|Text)");
        static readonly Regex Calls = new Regex(
            @"^(?:Chat|ReceiveChat|BroadcastChat|SendChat|ShowMessage|OutputMessage|AddOutputMessage|AddChat|SystemMessage|AddMessage|ShowHint|SetToolTip|DisplayMessage|SendMessage|DisplayHint|GetLocalization|AddItemHint|SetText|SetHint|AddHint|ShowNotification|ShowNotice|ReturnToOrigin)$");
        static readonly Regex Boxes = new Regex(@"(?:^|\.)(?:MirMessageBox|MirInputBox|MirAmountBox|MessageBox|ToolTip|MirLabel)$");
        static readonly Regex DefaultKey = new Regex(@"^nameof\((ClientTextKeys|ServerTextKeys)\.(\w+)\)$");

        static string LastName(ExpressionSyntax expression)
        {
            if (expression is MemberAccessExpressionSyntax member) return member.Name.Identifier.ValueText;
            if (expression is IdentifierNameSyntax identifier) return identifier.Identifier.ValueText;
            return "";
        }

        // 追溯同一方法内直接传给显示控件的局部变量，避免把不同窗口的同名变量混为一谈。
        static int Scope(SyntaxNode node) => node.Ancestors().FirstOrDefault(v =>
            v is BaseMethodDeclarationSyntax || v is LocalFunctionStatementSyntax ||
            v is AccessorDeclarationSyntax || v is TypeDeclarationSyntax)?.SpanStart ?? -1;

        static Dictionary<(int, string), string> FindDisplayInputs(SyntaxNode root)
        {
            var inputs = new Dictionary<(int, string), string>();
            foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (id.Parent is MemberAccessExpressionSyntax member &&
                    (member.Name == id || (LastName(member) != "ToList" && LastName(member) != "ToArray"))) continue;
                if (id.Parent is AssignmentExpressionSyntax assign && assign.Left == id) continue;
                if (id.Parent is InvocationExpressionSyntax call && call.Expression == id) continue;
                if (id.Parent is ArgumentSyntax argument && argument.Parent is BracketedArgumentListSyntax) continue;
                var target = DisplayTarget(id, null);
                if (target != null) inputs[(Scope(id), id.Identifier.ValueText)] = target;
            }
            return inputs;
        }

        static string DisplayTarget(SyntaxNode node, Dictionary<(int, string), string> inputs)
        {
            string Via(string name) => inputs != null && inputs.TryGetValue((Scope(node), name), out string target)
                ? name + " → " + target : null;
            foreach (var parent in node.Ancestors())
            {
                if (parent is AssignmentExpressionSyntax assignment)
                {
                    var field = LastName(assignment.Left);
                    if (field == "Name" && assignment.Parent?.Parent is ObjectCreationExpressionSyntax obj &&
                        obj.Type.ToString().Split('.').Last() == "GuildRank") return "GuildRank.Name";
                    return Fields.IsMatch(field) ? field : Via(field);
                }
                if (parent is VariableDeclaratorSyntax variable)
                    return Fields.IsMatch(variable.Identifier.ValueText) ? variable.Identifier.ValueText : Via(variable.Identifier.ValueText);
                if (parent is ReturnStatementSyntax || parent is ArrowExpressionClauseSyntax)
                {
                    var method = parent.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                    return method != null && DisplayMethods.IsMatch(method.Identifier.ValueText)
                        ? method.Identifier.ValueText : null;
                }
                if (parent is InvocationExpressionSyntax call)
                {
                    var name = LastName(call.Expression);
                    if (Calls.IsMatch(name)) return name;
                    if ((name == "Add" || name == "AddRange" || name == "Insert") &&
                        call.Expression is MemberAccessExpressionSyntax add)
                    {
                        var collection = LastName(add.Expression);
                        return collection == "Items" ? "Items." + name : Via(collection);
                    }
                    if (name == "Show" && call.Expression is MemberAccessExpressionSyntax member &&
                        Boxes.IsMatch(member.Expression.ToString())) return member.Expression + ".Show";
                    if (name != "Format" && name != "Concat" && name != "Join" &&
                        name != "ToList" && name != "ToArray") return null;
                }
                if (parent is ObjectCreationExpressionSyntax create)
                {
                    if (create.Initializer != null && create.Initializer.Span.Contains(node.Span)) continue;
                    return Boxes.IsMatch(create.Type.ToString()) ? create.Type.ToString() : null;
                }
                if (parent is ElementAccessExpressionSyntax access && access.Expression == node) continue;

                // 只接收最终文字，排除条件比较、字典键、日期/数字格式和插值表达式。
                if (parent is InterpolationSyntax || parent is ElementAccessExpressionSyntax ||
                    parent is StatementSyntax || parent is MemberDeclarationSyntax ||
                    (parent is BinaryExpressionSyntax binary && !binary.IsKind(SyntaxKind.AddExpression) &&
                     !binary.IsKind(SyntaxKind.CoalesceExpression))) break;
            }
            return null;
        }

        static string Literal(ExpressionSyntax expr)
        {
            if (expr is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                return literal.Token.ValueText;
            if (expr is InterpolatedStringExpressionSyntax template)
                return string.Concat(template.Contents.Select(part =>
                    part is InterpolatedStringTextSyntax text ? text.TextToken.ValueText : "{…}"));
            if (expr is BinaryExpressionSyntax concat && concat.IsKind(SyntaxKind.AddExpression) &&
                Literal(concat.Left) is string left && Literal(concat.Right) is string right) return left + right;
            return null;
        }

        public static IEnumerable<Hit> EnumDefaults(string path, string[] names)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);
            foreach (var type in tree.GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>())
            {
                if (!names.Contains(type.Identifier.ValueText)) continue;
                foreach (var member in type.Members)
                {
                    yield return new Hit {
                        Key = type.Identifier.ValueText + "_" + member.Identifier.ValueText,
                        Text = member.Identifier.ValueText, Source = "Enum",
                        Line = member.GetLocation().GetLineSpan().StartLinePosition.Line + 1
                    };
                }
            }
        }

        public static IEnumerable<Hit> Read(string path, bool defaults)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path);
            var root = tree.GetRoot();
            if (defaults)
            {
                foreach (var entry in root.DescendantNodes().OfType<InitializerExpressionSyntax>())
                {
                    if (entry.Expressions.Count != 2) continue;
                    var match = DefaultKey.Match(entry.Expressions[0].ToString());
                    if (!match.Success || !(Literal(entry.Expressions[1]) is string text)) continue;
                    yield return new Hit { Source = match.Groups[1].Value, Key = match.Groups[2].Value,
                        Line = entry.GetLocation().GetLineSpan().StartLinePosition.Line + 1, Text = text };
                }
                yield break;
            }

            var inputs = FindDisplayInputs(root);
            foreach (var node in root.DescendantNodes().OfType<ExpressionSyntax>())
            {
                if (!(node is LiteralExpressionSyntax || node is InterpolatedStringExpressionSyntax)) continue;
                var text = Literal(node);
                if (string.IsNullOrWhiteSpace(text) || !Regex.IsMatch(text, @"[A-Za-z]{2}")) continue;
                var target = DisplayTarget(node, inputs);
                if (target == null) continue;
                yield return new Hit { Source = "代码", Key = target,
                    Line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, Text = text };
            }
        }
    }
}
