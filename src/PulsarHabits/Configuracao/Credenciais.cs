using System.Runtime.InteropServices;

namespace PulsarHabits.Configuracao;

/// <summary>
/// Lê uma credencial genérica do Gerenciador de Credenciais do Windows (do usuário que roda o worker).
/// Cadastro, sem a senha passar por arquivo: cmdkey /generic:PulsarHabits-backup /user:backup /pass
/// (o cmdkey pede a senha). A senha nunca é logada.
/// </summary>
public static class Credenciais
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string Comment;
        public long LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string TargetAlias;
        public string UserName;
    }

    private const int CredTypeGeneric = 1;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    /// <summary>A senha, ou null se não houver credencial (ou fora do Windows).</summary>
    public static string? LerSenha(string alvo)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!CredRead(alvo, CredTypeGeneric, 0, out var ptr)) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(ptr);
            if (c.CredentialBlobSize == 0 || c.CredentialBlob == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(c.CredentialBlob, c.CredentialBlobSize / 2);
        }
        finally
        {
            CredFree(ptr);
        }
    }
}
