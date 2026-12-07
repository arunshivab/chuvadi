using System;

namespace Chuvadi.Internal.Crypto.Binary;

/// <summary>The RC4 stream cipher (.NET has none). Used only to read legacy Office binary encryption; never to protect new data.</summary>
internal struct Rc4
{
    private byte[] _s;
    private int _i, _j;

    public Rc4(ReadOnlySpan<byte> key)
    {
        if (key.Length is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(key));
        _s = new byte[256];
        for (int k = 0; k < 256; k++) _s[k] = (byte)k;
        int j = 0;
        for (int k = 0; k < 256; k++)
        {
            j = (j + _s[k] + key[k % key.Length]) & 0xFF;
            (_s[k], _s[j]) = (_s[j], _s[k]);
        }
        _i = 0;
        _j = 0;
    }

    /// <summary>XORs the next key-stream bytes into <paramref name="data"/> (encrypts and decrypts alike).</summary>
    public void Apply(Span<byte> data)
    {
        var s = _s;
        int i = _i, j = _j;
        for (int k = 0; k < data.Length; k++)
        {
            i = (i + 1) & 0xFF;
            j = (j + s[i]) & 0xFF;
            byte t = s[i];
            s[i] = s[j];
            s[j] = t;
            data[k] ^= s[(s[i] + s[j]) & 0xFF];
        }
        _i = i;
        _j = j;
    }

    /// <summary>Discards <paramref name="count"/> key-stream bytes.</summary>
    public void Skip(int count)
    {
        var s = _s;
        int i = _i, j = _j;
        for (int k = 0; k < count; k++)
        {
            i = (i + 1) & 0xFF;
            j = (j + s[i]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }
        _i = i;
        _j = j;
    }

    public void Clear()
    {
        if (_s is not null) Array.Clear(_s);
        _i = _j = 0;
    }
}
