using System.Security.Cryptography;
using JArvIs.Core.Paths;

namespace JArvIs.Response.Quarantine;

/// <summary>Clé stockée dans Config\quarantine.key, protégée par DPAPI (portée machine : le service et l'interface la lisent).</summary>
public sealed class QuarantineKeyStore : IQuarantineKeyStore
{
    private readonly string _file;
    private readonly object _lock = new();
    private byte[]? _key;

    public QuarantineKeyStore(JArvIsPaths paths) => _file = Path.Combine(paths.Config, "quarantine.key");

    public byte[] GetOrCreateKey()
    {
        lock (_lock)
        {
            if (_key is null)
            {
                if (File.Exists(_file))
                {
                    _key = ProtectedData.Unprotect(File.ReadAllBytes(_file), null, DataProtectionScope.LocalMachine);
                }
                else
                {
                    var key = RandomNumberGenerator.GetBytes(32);
                    Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

                    // Écriture en deux temps : un arrêt en plein milieu ne doit jamais laisser une clé tronquée.
                    var temp = _file + ".tmp";
                    File.WriteAllBytes(temp, ProtectedData.Protect(key, null, DataProtectionScope.LocalMachine));
                    File.Move(temp, _file);
                    _key = key;
                }
            }
            return _key.ToArray();
        }
    }
}