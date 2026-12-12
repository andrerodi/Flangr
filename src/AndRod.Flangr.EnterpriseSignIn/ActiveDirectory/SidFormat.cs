using System.Buffers.Binary;
using System.Text;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>Writes a binary security identifier as <c>S-1-5-21-…</c> (<c>SecurityIdentifier</c> is Windows-only).</summary>
internal static class SidFormat
{
    public static string ToString(byte[] binarySid)
    {
        ArgumentNullException.ThrowIfNull(binarySid);

        if (binarySid.Length < 8)
        {
            throw new ArgumentException("A binary SID has at least 8 bytes.", nameof(binarySid));
        }

        int subAuthorityCount = binarySid[1];
        if (binarySid.Length < 8 + (4 * subAuthorityCount))
        {
            throw new ArgumentException("The binary SID is shorter than its sub-authority count says.", nameof(binarySid));
        }

        // The 48-bit identifier authority is big-endian; the sub-authorities are little-endian.
        long authority = 0;
        for (int i = 2; i < 8; i++)
        {
            authority = (authority << 8) | binarySid[i];
        }

        var builder = new StringBuilder("S-").Append(binarySid[0]).Append('-').Append(authority);
        for (int i = 0; i < subAuthorityCount; i++)
        {
            uint sub = BinaryPrimitives.ReadUInt32LittleEndian(binarySid.AsSpan(8 + (4 * i)));
            builder.Append('-').Append(sub);
        }

        return builder.ToString();
    }
}
