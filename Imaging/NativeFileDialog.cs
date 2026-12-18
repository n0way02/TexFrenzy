using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace TexFrenzy.Imaging;

/// <summary>
/// Non-blocking native Win32 Open/Save File Dialog (no WinForms/WPF dependency).
/// </summary>
public static class NativeFileDialog
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string lpstrFilter;
        public string? lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public IntPtr lpstrFileTitle;
        public int nMaxFileTitle;
        public string? lpstrInitialDir;
        public string? lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string? lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string? lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

    [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetSaveFileNameW(ref OpenFileName ofn);

    private const int OfnPathMustExist = 0x00000800;
    private const int OfnFileMustExist = 0x00001000;
    private const int OfnNoChangeDir   = 0x00000008;
    private const int OfnOverwritePrompt = 0x00000002;

    public static void OpenFileAsync(string title, string filter, string? initialDir, Action<string?> onPicked)
    {
        var t = new Thread(() =>
        {
            string? picked = null;
            var fileBuf = Marshal.AllocHGlobal(4096 * 2);
            try
            {
                Marshal.WriteInt16(fileBuf, 0);
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    lpstrFilter = filter,
                    lpstrFile = fileBuf,
                    nMaxFile = 4096,
                    lpstrInitialDir = string.IsNullOrWhiteSpace(initialDir) ? null : initialDir,
                    lpstrTitle = title,
                    Flags = OfnPathMustExist | OfnFileMustExist | OfnNoChangeDir
                };
                if (GetOpenFileNameW(ref ofn))
                    picked = Marshal.PtrToStringUni(fileBuf);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "OpenFileDialog failed.");
            }
            finally
            {
                Marshal.FreeHGlobal(fileBuf);
            }
            onPicked(picked);
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    public static void SaveFileAsync(string title, string filter, string defaultExt, string defaultName, string? initialDir, Action<string?> onPicked)
    {
        var t = new Thread(() =>
        {
            string? picked = null;
            var fileBuf = Marshal.AllocHGlobal(4096 * 2);
            try
            {
                var nameChars = (defaultName + "\0").ToCharArray();
                Marshal.Copy(nameChars, 0, fileBuf, Math.Min(nameChars.Length, 4095));
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    lpstrFilter = filter,
                    lpstrFile = fileBuf,
                    nMaxFile = 4096,
                    lpstrInitialDir = string.IsNullOrWhiteSpace(initialDir) ? null : initialDir,
                    lpstrTitle = title,
                    lpstrDefExt = defaultExt,
                    Flags = OfnPathMustExist | OfnOverwritePrompt | OfnNoChangeDir
                };
                if (GetSaveFileNameW(ref ofn))
                    picked = Marshal.PtrToStringUni(fileBuf);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "SaveFileDialog failed.");
            }
            finally
            {
                Marshal.FreeHGlobal(fileBuf);
            }
            onPicked(picked);
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }
}
