using System;

namespace Chuvadi.Print
{
    /// <summary>
    /// How a job asks a vector page source to open its document (1.0.0, N1 and G1): the document's media type, and
    /// whether annotations and form-field appearances are drawn. Built from the job by
    /// <see cref="DocumentSubmission.VectorOpenOptions"/>.
    /// </summary>
    public sealed class VectorOpenOptions
    {
        private string _mediaType = MediaTypes.Pdf;

        /// <summary>The document's media type. Default <c>application/pdf</c>.</summary>
        public string MediaType
        {
            get => _mediaType;
            init => _mediaType = MediaTypes.Require(value, nameof(MediaType));
        }

        /// <summary>Whether annotations (comments, stamps and the like) are drawn. Default true.</summary>
        public bool IncludeAnnotations { get; init; } = true;

        /// <summary>Whether form-field appearances are drawn. Default true.</summary>
        public bool IncludeFormFields { get; init; } = true;

        /// <summary>True when the options leave annotations or form fields out.</summary>
        public bool LeavesContentOut => !IncludeAnnotations || !IncludeFormFields;
    }
}
