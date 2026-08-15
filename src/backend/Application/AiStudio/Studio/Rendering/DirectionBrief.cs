using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The chosen creative direction, reduced to exactly what the render pipeline needs. Both the planner
/// request and the composer brief take this ONE parameter instead of re-listing key/sentence/avoid/surface
/// positionally — three adjacent strings were trivially transposable, and every new direction field used to mean
/// the same edit in two records plus four test factories.
///
/// A value record, not the <see cref="CreativeDirection"/> entity: the pipeline has no business seeing an EF
/// aggregate's lifecycle methods (<c>Activate</c>, <c>SetThumbnail</c>) or its thumbnail/localization columns.</summary>
/// <param name="Key">Stable direction key, recorded on the recipe for provenance and reproduce.</param>
/// <param name="Sentence">The loose "world" clause dropped into the prompt.</param>
/// <param name="Avoid">Direction-specific negatives — folded into the prompt's closing guard, and given to the
/// planner up front so it plans WITHIN the limits instead of proposing scenes the composer must fight to suppress.</param>
/// <param name="Surface">Whether the piece sits on a tangible surface in this world (see <see cref="SurfaceMode"/>).</param>
/// <param name="Scale">How much of the frame the piece should occupy here (see <see cref="SubjectScale"/>).</param>
public sealed record DirectionBrief(
    string Key,
    string Sentence,
    string Avoid,
    SurfaceMode Surface,
    SubjectScale Scale
)
{
    public static DirectionBrief From(CreativeDirection direction) =>
        new(
            direction.Key,
            direction.DirectionSentence,
            direction.Avoid,
            direction.SurfaceMode,
            direction.SubjectScale
        );
}
