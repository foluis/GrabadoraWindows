using System.Runtime.InteropServices;

namespace Grabadora.BlazorHybrid;

internal static class RecordingExplorer
{
    public static void ShowInFolder(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Ya no se encuentra la grabación en su ubicación original.", filePath);

        Application.OleRequired();
        var result = SHParseDisplayName(Path.GetFullPath(filePath), 0, out var item, 0, 0);
        try
        {
            if (result != 0 || item == 0)
                throw new IOException("Windows no pudo localizar la grabación.", Marshal.GetExceptionForHR(result));

            // With a zero count, the absolute item ID selects this file in its parent folder.
            result = SHOpenFolderAndSelectItems(item, 0, 0, 0);
            if (result != 0)
                throw new IOException("Windows no pudo seleccionar la grabación en el Explorador.",
                    Marshal.GetExceptionForHR(result));
        }
        finally
        {
            Marshal.FreeCoTaskMem(item);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, nint context, out nint item, uint flags, nint attributes);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenFolderAndSelectItems(nint item, uint count, nint children, uint flags);
}
