namespace Chuvadi.Slides;

/// <summary>The file formats <see cref="Presentation.Sniff"/> tells apart. The names are the file types they stand for.</summary>
public enum SlidesFormat
{
    /// <summary>Not a presentation this library recognises (or not yet known).</summary>
    Unknown = 0,

    /// <summary>Office Open XML presentation: .pptx, .pptm, .ppsx, .ppsm, .potx, .potm.</summary>
    Pptx,

    /// <summary>OpenDocument presentation: .odp, .otp.</summary>
    Odp,

    /// <summary>PowerPoint 97–2003 binary presentation: .ppt, .pps, .pot. Read by Chuvadi.Slides.Legacy.</summary>
    Ppt,

    /// <summary>A password-protected Office Open XML file (a compound file holding an encrypted package). What is
    /// inside is known only after decryption.</summary>
    EncryptedPackage,
}
