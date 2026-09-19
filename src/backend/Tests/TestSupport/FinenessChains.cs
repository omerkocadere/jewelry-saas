using System.Linq.Expressions;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Lifts the hand-written <c>Purity == Karat.X ? KaratFineness.X : …</c> ternary chains back out of
/// an EF expression tree so a test can evaluate them directly.
/// </summary>
/// <remarks>
/// <para>Those chains exist because <c>KaratExtensions.GetFineness()</c> is a dictionary lookup EF
/// cannot translate, so the fineness table is mirrored by hand at every query site. Mirrored tables
/// drift: adding a karat to the enum and forgetting a chain compiles clean and silently yields the
/// chain's fall-through branch.</para>
///
/// <para><b>One caller, <c>PriceSortFinenessChainTests</c>,</b> for the mirror inside
/// <c>GetProductsQueryHandler.PriceSortExpression</c>. That expression answers a <i>price</i> — the
/// fineness multiplied by a net weight, an işçilik and one of five rates — so evaluating it whole says
/// nothing about which branch the purity took; and its fall-through is a real fineness
/// (<c>Silver999Fineness</c>) rather than a nought, so a missing karat cannot be spotted from the
/// outside at all. Lifting the chain out gives a <c>Karat? → decimal</c> that can be compared to
/// <c>GetFineness()</c> member by member, which is the only way that mirror is checkable.</para>
///
/// <para>The other mirror, <c>StockValuation.Measure</c>, needs none of this: it is a projection over
/// scalar columns, so <c>StockValuationTests</c> runs it client-side and compares whole rows against
/// <c>ProductCost</c>. The sales report used to hold a third, in a projection this class was written
/// around; it reads a sealed figure now and mirrors nothing.</para>
/// </remarks>
internal static class FinenessChains
{
    /// <summary>
    /// Finds every fineness chain in <paramref name="expression"/> and compiles each into a callable
    /// <c>Karat? → decimal</c>, in source order.
    /// </summary>
    internal static IReadOnlyList<Func<Karat?, decimal>> Extract(Expression expression)
    {
        var collector = new ChainCollector();
        collector.Visit(expression);

        return [.. collector.Heads.Select(Compile)];
    }

    private static Func<Karat?, decimal> Compile(ConditionalExpression head)
    {
        var purity = Expression.Parameter(typeof(Karat?), "purity");
        Expression body = new PurityRebinder(purity).Visit(head);

        // The chains yield decimal in one place and decimal? in another (the price expression sits
        // inside a nullable arithmetic tree). Normalise to decimal.
        if (body.Type != typeof(decimal))
            body = Expression.Convert(body, typeof(decimal));

        return Expression.Lambda<Func<Karat?, decimal>>(body, purity).Compile();
    }

    /// <summary>Collects the head of each ternary chain that switches on <see cref="Product.Purity"/>.</summary>
    private sealed class ChainCollector : ExpressionVisitor
    {
        private readonly HashSet<Expression> _tails = [];

        internal List<ConditionalExpression> Heads { get; } = [];

        protected override Expression VisitConditional(ConditionalExpression node)
        {
            if (IsPurityTest(node.Test) && !_tails.Contains(node))
            {
                Heads.Add(node);

                // Walk the chain and mark every continuation, so only the head is reported.
                for (var tail = node.IfFalse; tail is ConditionalExpression c; tail = c.IfFalse)
                    _tails.Add(c);
            }

            return base.VisitConditional(node);
        }

        /// <summary>True when <paramref name="node"/> is a <c>&lt;something&gt;.Purity == Karat.X</c> test.</summary>
        private static bool IsPurityTest(Expression node) =>
            node is BinaryExpression { NodeType: ExpressionType.Equal } binary
            && FindPurityMember(binary.Left) is not null;

        /// <summary>Unwraps the conversions EF inserts around a nullable enum member access.</summary>
        private static MemberExpression? FindPurityMember(Expression node)
        {
            while (node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
                node = unary.Operand;

            return node is MemberExpression { Member.Name: nameof(Product.Purity) } member ? member : null;
        }
    }

    /// <summary>Swaps <c>p.Purity</c> for a standalone <c>Karat?</c> parameter.</summary>
    private sealed class PurityRebinder(ParameterExpression purity) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Member.Name == nameof(Product.Purity) ? purity : base.VisitMember(node);
    }
}
