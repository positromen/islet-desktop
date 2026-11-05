using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using global::Windows.Win32;
using global::Windows.Win32.Security.Credentials;
using Islet.Core.Secrets;

namespace Islet.Platform.Secrets;

/// <summary>
/// PLT-03 / AGT-25: secrets live only in Windows Credential Manager as generic credentials named
/// "Islet/&lt;name&gt;", per user. Never in settings, the database or logs.
/// </summary>
public sealed class CredentialStore : ISecretStore
{
    private const int ErrorNotFound = 1168;

    public unsafe void Set(string name, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(secret);
        var blob = Encoding.UTF8.GetBytes(secret);
        fixed (char* target = Target(name))
        fixed (char* user = Environment.UserName)
        fixed (byte* data = blob)
        {
            var credential = new CREDENTIALW
            {
                Type = CRED_TYPE.CRED_TYPE_GENERIC,
                TargetName = target,
                UserName = user,
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = data,
                Persist = CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!PInvoke.CredWrite(in credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Couldn't save the secret to Credential Manager");
            }
        }

        Array.Clear(blob);
    }

    public unsafe string? Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!PInvoke.CredRead(Target(name), CRED_TYPE.CRED_TYPE_GENERIC, out var credential))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == ErrorNotFound ? null : throw new Win32Exception(error, "Couldn't read the secret from Credential Manager");
        }

        try
        {
            return Encoding.UTF8.GetString(credential->CredentialBlob, (int)credential->CredentialBlobSize);
        }
        finally
        {
            PInvoke.CredFree(credential);
        }
    }

    public bool Delete(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (PInvoke.CredDelete(Target(name), CRED_TYPE.CRED_TYPE_GENERIC))
        {
            return true;
        }

        var error = Marshal.GetLastPInvokeError();
        return error == ErrorNotFound ? false : throw new Win32Exception(error, "Couldn't delete the secret from Credential Manager");
    }

    public int DeleteAll() => List().Count(Delete);

    public unsafe IReadOnlyList<string> List()
    {
        uint count;
        CREDENTIALW** list;
        bool listed;
        fixed (char* filter = Target("*"))
        {
            listed = PInvoke.CredEnumerate(filter, 0, &count, &list);
        }

        if (!listed)
        {
            var error = Marshal.GetLastPInvokeError();
            return error == ErrorNotFound ? [] : throw new Win32Exception(error, "Couldn't list Islet's secrets in Credential Manager");
        }

        var targets = new List<string>();
        try
        {
            for (var i = 0; i < count; i++)
            {
                if (list[i]->Type == CRED_TYPE.CRED_TYPE_GENERIC && list[i]->TargetName.ToString() is { } name
                    && name.StartsWith(Target(string.Empty), StringComparison.Ordinal))
                {
                    targets.Add(name[Target(string.Empty).Length..]);
                }
            }
        }
        finally
        {
            PInvoke.CredFree(list);
        }

        return targets;
    }

    private static string Target(string name) => $"Islet/{name}";
}
