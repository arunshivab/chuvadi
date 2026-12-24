using System;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// What a <see cref="MapiWarning"/> reports (D-505: nothing in a file is skipped, approximated or dropped without a
/// warning). A warning never changes a value: the data it is about stays exactly as stored, and is reachable.
/// </summary>
public enum MapiWarningCode
{
    // ---- Structure (MapiMessage.Warnings) -----------------------------------------------------------------------

    /// <summary>.msg: a stream or storage that no property entry and no recipient or attachment numbering names.
    /// It is not read; <see cref="MapiMessage.GetStorageEntries"/> lists it.</summary>
    UnreferencedEntry,
    /// <summary>.msg: the property stream's header gives a recipient or attachment count that differs from the
    /// storages found. The storages found are what the message holds.</summary>
    CountMismatch,
    /// <summary>.msg: a PtypObject property that is not an attachment's data (a storage the model has no slot for).
    /// <see cref="MapiProperty.GetObjectStorageEntries"/> lists it.</summary>
    ObjectStorageProperty,
    /// <summary>The same property id appears more than once in one object. Typed members use the first; every one is
    /// in the property bag.</summary>
    DuplicateProperty,
    /// <summary>TNEF: padding bytes after a value are not zero.</summary>
    NonZeroPadding,
    /// <summary>TNEF: an old-style attribute (a DTR date, attFrom's TRP, attPriority outside 1 to 3 or shorter than
    /// 2 bytes, or an empty attMessageStatus) could not be read, so the typed value it would give is null. The
    /// attribute keeps its bytes.</summary>
    LegacyValueUnreadable,
    /// <summary>TNEF: <see cref="MapiMessage.MessageClass"/> is the newer name [MS-OXTNEF] 2.3.3.4 gives for an
    /// old-style class name; the stored name is in the attribute.</summary>
    LegacyClassMapped,
    /// <summary>TNEF: an old-style attOwner or attSentFor attribute is present but <see cref="MapiMessage.SentRepresenting"/>
    /// is null. [MS-OXTNEF] defines them as meeting attributes and gives attSentFor no byte layout, so they are not mapped
    /// to a typed member (Arun's decision, D-529); their bytes are in <see cref="MapiMessage.TnefAttributes"/>.</summary>
    LegacyAttributeNotMapped,
    /// <summary>TNEF: bytes follow the last complete attribute (<see cref="MapiMessage.TrailingDataOffset"/>).</summary>
    TnefTrailingData,
    /// <summary>A stored value a typed member can't represent (D-511, MP-03): Importance, Sensitivity or NativeBody
    /// outside its enum (the member is null), a recipient type or attachment method outside the spec's values (the member
    /// is Unknown). <see cref="MapiWarning.Detail"/> gives the stored number; the property keeps it.</summary>
    TypedValueOutOfRange,
    /// <summary>A typed text member (MessageClass, Subject, DisplayTo, an address, an attachment's FileName and so on)
    /// ends in U+0000 because the stored property does: many writers store the terminator. The member keeps it, exactly
    /// as stored (D-518), so compare with that in mind; <see cref="MapiWarning.Detail"/> names the member.</summary>
    TypedValueTrailingNul,

    // ---- RTF bodies (the out-warnings overloads of GetRtfBody, GetHtmlFromRtf and GetTextFromRtf) ------------------

    /// <summary>Compressed RTF: bytes follow the value COMPSIZE declares. They are not part of the RTF.</summary>
    CompressedRtfTrailingBytes,
    /// <summary>Pictures (<c>\pict</c>, <c>\shppict</c>, <c>\nonshppict</c>) outside <c>\htmlrtf</c> are not in the
    /// HTML or text.</summary>
    PictureOmitted,
    /// <summary>Embedded objects (<c>\object</c>, <c>\objdata</c>) outside <c>\htmlrtf</c> are not in the output.</summary>
    ObjectOmitted,
    /// <summary><c>\bin</c> data outside <c>\htmlrtf</c> is not in the output (it is never text).</summary>
    BinaryOmitted,
    /// <summary>A field instruction (<c>\fldinst</c>, for example a hyperlink's target) is not in the output; only the
    /// field's result is. <see cref="MapiWarning.Detail"/> gives the instruction text.</summary>
    FieldInstructionOmitted,
    /// <summary>A destination that holds readable text (annotations, headers and footers, index and table-of-contents
    /// entries, list-number text) is not in the output. Also an ignorable (<c>\*</c>) destination the reader doesn't
    /// know that holds text, such as the Unicode copy <c>\*\ud</c> of <c>\upr</c> text: RTF says a reader skips it
    /// (D-523). <see cref="MapiWarning.Detail"/> names it.</summary>
    TextDestinationOmitted,
    /// <summary>A page, section, column, table-cell or table-row break (<c>\page</c>, <c>\sect</c>, <c>\column</c>,
    /// <c>\cell</c>, <c>\row</c>) outside <c>\htmlrtf</c> has no counterpart in the output.</summary>
    StructureOmitted,
    /// <summary><c>\chdate</c>, <c>\chtime</c>, <c>\chpgn</c>, <c>\sectnum</c> and the like stand for a value worked out
    /// when a document is shown; the RTF stores no value, so nothing is in the output (D-523).
    /// <see cref="MapiWarning.Detail"/> lists them with counts.</summary>
    DynamicValueOmitted,
    /// <summary><c>\*\mhtmltag</c> groups were skipped, as [MS-OXRTFEX] 2.1.3.1.5 says a reader should.</summary>
    MhtmlTagSkipped,
    /// <summary>Bytes the RTF's code page cannot decode became U+FFFD.</summary>
    InvalidBytesReplaced,
    /// <summary>Text in a font whose <c>\fcharset</c> names no code page (for example 2, the symbol set) was decoded
    /// with the RTF's default code page, which may not be what the font shows.</summary>
    RtfCharsetWithoutCodePage,
    /// <summary>A lone surrogate (from <c>\uN</c>) became U+FFFD in UTF-8 output, which cannot hold it.</summary>
    LoneSurrogateReplaced,
    /// <summary>The RTF ends inside a group: what was read is returned.</summary>
    RtfTruncated,
    /// <summary>Bytes follow the RTF's outermost group. They are not read.</summary>
    RtfTrailingBytes,
}

/// <summary>One thing a reader or a conversion did not carry into its output, and where it is.</summary>
public sealed class MapiWarning
{
    internal MapiWarning(MapiWarningCode code, string? path, long? offset, string detail)
    {
        Code = code;
        Path = path;
        Offset = offset;
        Detail = detail;
    }

    public MapiWarningCode Code { get; }
    /// <summary>The storage path (.msg) or object path (TNEF) the warning is about, when it has one.</summary>
    public string? Path { get; }
    /// <summary>A byte offset in the file or in the RTF, when the warning has one.</summary>
    public long? Offset { get; }
    /// <summary>A plain description, with counts and names. Stored text quoted here is exactly as stored.</summary>
    public string Detail { get; }

    public override string ToString() =>
        $"{Code}{(Path is null ? "" : " at " + Path)}{(Offset is long o ? " (byte " + o + ")" : "")}: {Detail}";
}
