using System.Reflection;

namespace Praxelyr;

internal static class IconFactory
{
    public static Icon Create(int size = 32)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Praxelyr.ico")
            ?? throw new InvalidOperationException("Embedded icon resource Praxelyr.ico is missing.");
        return new Icon(stream, size, size);
    }
}
