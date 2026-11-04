namespace Islet.Core.Secrets;

/// <summary>PLT-03: where API keys and tokens live. The Windows implementation is Credential Manager.</summary>
public interface ISecretStore
{
    void Set(string name, string secret);

    /// <summary>The secret, or null when none is stored under <paramref name="name"/>.</summary>
    string? Get(string name);

    /// <summary>Returns false when there was nothing to delete.</summary>
    bool Delete(string name);
}
