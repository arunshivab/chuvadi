using System.Collections.Generic;

namespace Chuvadi.Slides;

// 1.2.0 (Rule 5 approved, D-529). 

/// <summary>
/// A named group of slides (.pptx sections, [MS-PPTX] §2.3.1.25 <c>p14:sectionLst</c>). <see cref="SlideIndexes"/> are
/// <see cref="Slide.Index"/> values in the stored order; a reference to a slide that does not exist is reported and left out.
/// </summary>
public sealed record SlideSection(string Name, string? Id, IReadOnlyList<int> SlideIndexes);

/// <summary>
/// A custom show: slides played in a stored order (.pptx <c>p:custShow</c>; .odp <c>presentation:show</c>; .ppt named
/// show). A slide may be listed more than once. A reference to a slide that does not exist is reported and left out.
/// </summary>
public sealed record CustomShow(string Name, string? Id, IReadOnlyList<int> SlideIndexes);
