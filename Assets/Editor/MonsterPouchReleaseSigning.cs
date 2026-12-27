using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEngine;

// Editor-only, Windows CurrentUser DPAPI. Never serializes/logs decrypted credentials.
public static class MonsterPouchReleaseSigning
{
    [Serializable] sealed class Config { public string keystorePath, alias, certificateSha256; }
    static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonstersOfEronya", "AndroidSigning");
    static string ConfigPath => Path.Combine(DirectoryPath, "upload-key.json");
    public static bool HasConfiguration => File.Exists(ConfigPath);

    public static IDisposable UseConfiguredUploadKey()
    {
        if (Application.platform != RuntimePlatform.WindowsEditor)
            throw new InvalidOperationException("La credencial DPAPI requiere la cuenta Windows que la configuró.");
        if (!HasConfiguration)
            throw new InvalidOperationException("Configura primero la clave de subida fuera del repositorio con BuildTools/Configure-AndroidUploadSigning.ps1. No se creará otra clave automáticamente.");
        var config = JsonUtility.FromJson<Config>(File.ReadAllText(ConfigPath));
        if (config == null || string.IsNullOrWhiteSpace(config.keystorePath) || !Path.IsPathRooted(config.keystorePath) ||
            !File.Exists(config.keystorePath) || string.IsNullOrWhiteSpace(config.alias))
            throw new InvalidDataException("La configuración local de firma está incompleta. Se conserva sin reemplazarla.");
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(config.keystorePath).StartsWith(project, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La clave privada debe estar fuera del proyecto.");
        // Decrypt before changing any PlayerSettings. Failure preserves the previous configuration.
        string storePass = UnprotectFile("storepass.dpapi"), aliasPass = UnprotectFile("aliaspass.dpapi");
        var snapshot = new SigningScope();
        try
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = config.keystorePath;
            PlayerSettings.Android.keyaliasName = config.alias;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasPass = aliasPass;
            return snapshot;
        }
        catch { snapshot.Dispose(); throw; }
    }

    sealed class SigningScope : IDisposable
    {
        readonly bool custom = PlayerSettings.Android.useCustomKeystore;
        readonly string path = PlayerSettings.Android.keystoreName, alias = PlayerSettings.Android.keyaliasName,
            storePass = PlayerSettings.Android.keystorePass, aliasPass = PlayerSettings.Android.keyaliasPass;
        bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            try
            {
                PlayerSettings.Android.keystoreName = path;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keystorePass = storePass;
                PlayerSettings.Android.keyaliasPass = aliasPass;
                PlayerSettings.Android.useCustomKeystore = custom;
            }
            finally { disposed = true; }
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct DataBlob { public int length; public IntPtr data; }
    [DllImport("crypt32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CryptUnprotectData(ref DataBlob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

    static string UnprotectFile(string file)
    {
        string hex = File.ReadAllText(Path.Combine(DirectoryPath, file)).Trim();
        if (hex.Length == 0 || hex.Length % 2 != 0 || hex.Length > 131072)
            throw new InvalidDataException("Credencial DPAPI inválida; no se modifica la clave existente.");
        var encrypted = new byte[hex.Length / 2];
        for (int i=0; i<encrypted.Length; i++) encrypted[i] = Convert.ToByte(hex.Substring(i*2,2),16);
        var input = new DataBlob { length=encrypted.Length, data=Marshal.AllocHGlobal(encrypted.Length) };
        var output = new DataBlob();
        byte[] clear = null;
        try
        {
            Marshal.Copy(encrypted,0,input.data,encrypted.Length);
            if (!CryptUnprotectData(ref input,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,1,out output))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "No se pudo abrir la credencial con esta cuenta Windows.");
            clear = new byte[output.length]; Marshal.Copy(output.data,clear,0,clear.Length);
            return Encoding.Unicode.GetString(clear);
        }
        finally
        {
            if (clear != null) Array.Clear(clear,0,clear.Length);
            if (output.data != IntPtr.Zero) { for(int i=0;i<output.length;i++) Marshal.WriteByte(output.data,i,0); LocalFree(output.data); }
            Marshal.FreeHGlobal(input.data);
        }
    }
}
