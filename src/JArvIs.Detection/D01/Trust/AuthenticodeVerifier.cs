using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Trust;

/// <summary>
/// Vérification de la signature Authenticode via WinVerifyTrust (wintrust.dll).
/// Valide réellement la chaîne de confiance, ne se contente pas de lire le certificat.
/// </summary>
public sealed class AuthenticodeVerifier : IAuthenticodeVerifier
{
    // GUID de l'action GenericVerifyV2 : {00AAC56B-CD44-11d0-8CC2-00C04FC295EE}
    private static readonly Guid WinTrustActionGenericVerifyV2 = new(
        0x00AAC56B, 0xCD44, 0x11d0, 0x8C, 0xC2, 0x00, 0xC0, 0x4F, 0xC2, 0x95, 0xEE);

    private const uint WTD_UI_NONE = 2;
    private const uint WTD_REVOKE_NONE = 0;
    private const uint WTD_CHOICE_FILE = 1;
    private const uint WTD_STATEACTION_VERIFY = 1;
    private const uint WTD_STATEACTION_CLOSE = 2;
    private const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 0x1000;

    private static readonly SignatureInfo Invalid = new(false, null);

    private readonly ILogger<AuthenticodeVerifier> _logger;

    public AuthenticodeVerifier(ILogger<AuthenticodeVerifier> logger)
    {
        _logger = logger;
    }

    public SignatureInfo Verify(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return Invalid;

            return VerifyWithWinTrust(filePath);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Échec de la vérification de signature pour {Chemin}.", filePath);
            return Invalid;
        }
    }

    private static SignatureInfo VerifyWithWinTrust(string filePath)
    {
        var filePathPtr = Marshal.StringToCoTaskMemUni(filePath);
        var fileInfoPtr = IntPtr.Zero;
        var trustDataPtr = IntPtr.Zero;

        try
        {
            // Préparer WinTrustFileInfo
            var fileInfo = new WinTrustFileInfo
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                pcwszFilePath = filePathPtr,
                hFile = IntPtr.Zero,
                pgKnownSubject = IntPtr.Zero
            };

            fileInfoPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);

            // Préparer WinTrustData pour la vérification
            var trustData = new WinTrustData
            {
                cbStruct = (uint)Marshal.SizeOf<WinTrustData>(),
                pPolicyCallbackData = IntPtr.Zero,
                pSIPClientData = IntPtr.Zero,
                dwUIChoice = WTD_UI_NONE,
                fdwRevocationChecks = WTD_REVOKE_NONE,
                dwUnionChoice = WTD_CHOICE_FILE,
                pFile = fileInfoPtr,
                dwStateAction = WTD_STATEACTION_VERIFY,
                hWVTStateData = IntPtr.Zero,
                pwszURLReference = IntPtr.Zero,
                dwProvFlags = WTD_CACHE_ONLY_URL_RETRIEVAL,
                dwUIContext = 0,
                pSignatureSettings = IntPtr.Zero
            };

            trustDataPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustData>());
            Marshal.StructureToPtr(trustData, trustDataPtr, false);

            var actionId = WinTrustActionGenericVerifyV2;
            var result = WinVerifyTrust(IntPtr.Zero, ref actionId, trustDataPtr);

            if (result != 0)
                return Invalid;

            var publisher = GetPublisher(filePath);
            return new SignatureInfo(true, publisher);
        }
        finally
        {
            // Fermer l'état avec StateAction = Close
            if (trustDataPtr != IntPtr.Zero)
            {
                try
                {
                    var closeData = Marshal.PtrToStructure<WinTrustData>(trustDataPtr);
                    if (closeData.hWVTStateData != IntPtr.Zero)
                    {
                        closeData.dwStateAction = WTD_STATEACTION_CLOSE;
                        Marshal.StructureToPtr(closeData, trustDataPtr, false);

                        var closeActionId = WinTrustActionGenericVerifyV2;
                        _ = WinVerifyTrust(IntPtr.Zero, ref closeActionId, trustDataPtr);
                    }
                }
                catch
                {
                    // Ignorer les erreurs lors du nettoyage
                }

                Marshal.FreeCoTaskMem(trustDataPtr);
            }

            if (fileInfoPtr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(fileInfoPtr);

            if (filePathPtr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(filePathPtr);
        }
    }

    private static string? GetPublisher(string filePath)
    {
        // SYSLIB0057 : CreateFromSignedFile est la seule méthode prévue par le dossier
        // de conception (chapitre 15.4) pour extraire l'éditeur après WinVerifyTrust.
#pragma warning disable SYSLIB0057
        using var cert = X509Certificate.CreateFromSignedFile(filePath);
#pragma warning restore SYSLIB0057

        if (cert.Subject.Contains("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase))
            return "Microsoft";

        var subject = cert.Subject;
        var oIndex = subject.IndexOf("O=", StringComparison.OrdinalIgnoreCase);
        if (oIndex >= 0)
        {
            var start = oIndex + 2;
            var end = subject.IndexOf(',', start);
            return end > start ? subject[start..end].Trim() : subject[start..].Trim();
        }

        return cert.Subject;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(
        IntPtr hwnd,
        ref Guid pgActionID,
        IntPtr pWVTData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }
}
