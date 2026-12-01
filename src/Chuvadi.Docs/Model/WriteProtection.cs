using System.Collections.Generic;
using Chuvadi.Docs.Internal;

namespace Chuvadi.Docs.Model;

/// <summary>
/// Word's "password to modify" and "read-only recommended" (<c>w:writeProtection</c> in settings.xml; 2.5.0, D-437).
/// Word asks for the password before letting a user edit the document, and otherwise opens it read-only; with
/// <see cref="ReadOnlyRecommended"/> it suggests opening read-only. It is a cooperative setting, not encryption: the
/// content stays readable (use <see cref="EncryptionOptions"/> for a password to open).
/// <para>A loaded document keeps the element exactly as the file has it, every attribute in its order, so a document
/// that passes through Chuvadi.Docs still asks for its modify password. <see cref="Document.SetWriteProtection"/>
/// replaces it with Word's own form, and <see cref="Document.CheckWriteProtection"/> checks a password against it
/// (the same names as Chuvadi.Sheets, D-440).</para>
/// </summary>
public sealed class WriteProtection
{
    /// <summary>The element's attributes as the file or <see cref="Document.SetWriteProtection"/> gave them, in order.</summary>
    internal IReadOnlyList<(string? Prefix, string LocalName, string NamespaceUri, string Value)> Attributes { get; }

    internal WriteProtection(IReadOnlyList<(string? Prefix, string LocalName, string NamespaceUri, string Value)> attributes)
        => Attributes = attributes;

    /// <summary>True when Word suggests opening the document read-only (<c>w:recommended</c>).</summary>
    public bool ReadOnlyRecommended => WordPasswordHash.Get(Attributes, "recommended") is "1" or "true" or "on";

    /// <summary>True when a password to modify is stored (a hash, never the password).</summary>
    public bool HasPassword => WordPasswordHash.HasPassword(Attributes);

    /// <summary>The hash algorithm of the stored password, as Word names it ("SHA-512", "SHA-1", …), or null.</summary>
    public string? AlgorithmName => WordPasswordHash.AlgorithmName(Attributes);

    /// <summary>The number of hash iterations stored with the password, or null.</summary>
    public int? SpinCount => WordPasswordHash.SpinCount(Attributes);

    /// <summary>Word's form for a new password: the legacy <c>crypt*</c> attributes with iterated SHA-512, as Word 2010 and later write them.</summary>
    internal static WriteProtection Create(string? password, bool readOnlyRecommended, int spinCount)
    {
        var a = new List<(string?, string, string, string)>();
        if (readOnlyRecommended) a.Add(("w", "recommended", WordPasswordHash.W, "1"));
        if (password is not null) a.AddRange(WordPasswordHash.NewHashAttributes(WordPasswordHash.PlainInput(password), spinCount));
        return new WriteProtection(a);
    }

    /// <summary>The password to modify is hashed as UTF-16LE (measured on a file Word wrote), not through the legacy key.</summary>
    internal bool Check(string password, int? maxSpinCount)
        => WordPasswordHash.Matches(Attributes, "password to modify", new[] { WordPasswordHash.PlainInput(password) }, maxSpinCount);
}
