using System;
using System.Collections.Generic;
using Chuvadi.Docs.Internal;

namespace Chuvadi.Docs.Model;

/// <summary>
/// Word's "restrict editing" (<c>w:documentProtection</c> in settings.xml; 2.5.0, D-441): which edits Word allows
/// (<see cref="Mode"/>), whether the restriction is on (<see cref="Enforced"/>), and the hash of the password that lifts it.
/// It is cooperative: anyone can read the content, and Chuvadi.Docs itself does not enforce it.
/// <para>A loaded document keeps the element exactly as the file has it, every attribute in its order; before 2.5.0 it
/// was lost on save. <see cref="Document.Protect"/> replaces it with Word's own form, and
/// <see cref="Document.CheckDocumentProtection"/> checks a password against it.</para>
/// </summary>
public sealed class DocumentProtection
{
    internal IReadOnlyList<(string? Prefix, string LocalName, string NamespaceUri, string Value)> Attributes { get; }

    internal DocumentProtection(IReadOnlyList<(string? Prefix, string LocalName, string NamespaceUri, string Value)> attributes)
        => Attributes = attributes;

    /// <summary>
    /// The edits Word allows (<c>w:edit</c>), or null for none named ("none" or absent; Word then restricts formatting only,
    /// when <c>w:formatting</c> says so).
    /// </summary>
    public DocumentProtectionMode? Mode => WordPasswordHash.Get(Attributes, "edit") switch
    {
        "readOnly" => DocumentProtectionMode.ReadOnly,
        "comments" => DocumentProtectionMode.Comments,
        "trackedChanges" => DocumentProtectionMode.TrackedChanges,
        "forms" => DocumentProtectionMode.Forms,
        _ => null,
    };

    /// <summary>True when the restriction is on (<c>w:enforcement</c>). Word keeps the settings of a restriction that is off.</summary>
    public bool Enforced => WordPasswordHash.Get(Attributes, "enforcement") is "1" or "true" or "on";

    /// <summary>True when a password is stored (a hash, never the password). Without one, anyone can stop the protection.</summary>
    public bool HasPassword => WordPasswordHash.HasPassword(Attributes);

    /// <summary>The hash algorithm of the stored password, as Word names it ("SHA-512", "SHA-1", …), or null.</summary>
    public string? AlgorithmName => WordPasswordHash.AlgorithmName(Attributes);

    /// <summary>The number of hash iterations stored with the password, or null.</summary>
    public int? SpinCount => WordPasswordHash.SpinCount(Attributes);

    /// <summary>Word's form, in Word's attribute order: edit, enforcement, then the SHA-512 hash of the legacy key.</summary>
    internal static DocumentProtection Create(string password, DocumentProtectionMode mode, int spinCount)
    {
        var a = new List<(string?, string, string, string)>
        {
            ("w", "edit", WordPasswordHash.W, mode switch
            {
                DocumentProtectionMode.ReadOnly => "readOnly",
                DocumentProtectionMode.Comments => "comments",
                DocumentProtectionMode.TrackedChanges => "trackedChanges",
                DocumentProtectionMode.Forms => "forms",
                _ => throw new ArgumentOutOfRangeException(nameof(mode)),
            }),
            ("w", "enforcement", WordPasswordHash.W, "1"),
        };
        a.AddRange(WordPasswordHash.NewHashAttributes(WordPasswordHash.LegacyInput(password), spinCount));
        return new DocumentProtection(a);
    }

    /// <summary>
    /// Word hashes this password through its legacy key (ECMA-376 Part 1, §17.15.1.29). The plain UTF-16LE form is also
    /// accepted: Chuvadi.Docs 2.4 and earlier wrote that, and their owners must still get in.
    /// </summary>
    internal bool Check(string password, int? maxSpinCount)
        => WordPasswordHash.Matches(Attributes, "restrict-editing",
            new[] { WordPasswordHash.LegacyInput(password), WordPasswordHash.PlainInput(password) }, maxSpinCount);
}
