using System;
using System.Collections.Generic;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// A property parameter, as written: <c>TYPE=work,voice</c> is one parameter with two values. A vCard 2.1 bare
/// parameter (<c>TEL;WORK;VOICE:</c>) is kept with <see cref="IsBare"/> = true, the token as <see cref="Name"/> and no
/// values; <see cref="VCardProperty.Types"/> counts bare tokens as types. In vCard 4.0 files the RFC 6868 escapes
/// (^n, ^^, ^') are already decoded.
/// </summary>
public sealed class VCardParameter
{
    public VCardParameter(string name, params string[] values)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Values = new List<string>(values ?? Array.Empty<string>());
    }

    internal VCardParameter(string name, List<string> values, bool bare)
    {
        Name = name;
        Values = values;
        IsBare = bare;
    }

    /// <summary>The name as written (case kept).</summary>
    public string Name { get; set; }

    /// <summary>The values, in order. A quoted value is given without its quotes.</summary>
    public IList<string> Values { get; }

    /// <summary>True for a vCard 2.1 bare parameter (a token with no "=").</summary>
    public bool IsBare { get; }

    public override string ToString() => IsBare ? Name : Name + "=" + string.Join(",", Values);
}
