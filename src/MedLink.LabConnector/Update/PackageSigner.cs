// =============================================================================
// MedLink LIS Analyzer Connector — підпис і перевірка пакетів оновлення (FR-TND-035).
// Підпис: RSA-SHA256 (PKCS#1 v1.5) над рядком «version|sha256» пакета; відкритий ключ записується
// в локальні налаштування коннектора (Local:UpdatePublicKeyPem / UpdatePublicKeyFile), закритий зберігається у розробника.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LabConnector.Update;

public static class PackageSigner
{
    public static string Sha256Hex(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    public static string SignedText(string version, string sha256) => $"{version.Trim()}|{sha256.Trim().ToLowerInvariant()}";

    /// <summary>Створює маніфест пакета із підписом закритим ключем (PEM).</summary>
    public static ConnectorUpdateManifestDto Sign(string zipPath, string version, string privateKeyPem, string? notes = null)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        var sha = Sha256Hex(zipPath);
        var sig = rsa.SignData(Encoding.UTF8.GetBytes(SignedText(version, sha)), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return new ConnectorUpdateManifestDto
        {
            Version = version, FileName = Path.GetFileName(zipPath), Sha256 = sha, Signature = Convert.ToBase64String(sig),
            SizeBytes = new FileInfo(zipPath).Length, Notes = notes, PublishedAt = DateTime.UtcNow,
        };
    }

    /// <summary>Перевіряє хеш і підпис завантаженого файлу; повертає null, якщо пакет дійсний, інакше — причину відхилення.</summary>
    public static string? Verify(ConnectorUpdateManifestDto manifest, string filePath, string? publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(publicKeyPem)) return "не налаштовано відкритий ключ підпису пакетів (Local:UpdatePublicKeyPem)";
        if (!File.Exists(filePath)) return "файл пакета не знайдено";
        var actual = Sha256Hex(filePath);
        if (!string.Equals(actual, manifest.Sha256, StringComparison.OrdinalIgnoreCase)) return "контрольна сума пакета не збігається (файл пошкоджено)";
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            var ok = rsa.VerifyData(Encoding.UTF8.GetBytes(SignedText(manifest.Version, manifest.Sha256)), Convert.FromBase64String(manifest.Signature ?? ""), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return ok ? null : "підпис пакета недійсний";
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException) { return "підпис пакета недійсний: " + ex.Message; }
    }

    /// <summary>Нова пара ключів RSA-3072 (PEM): закритий — для випуску, відкритий — у налаштування коннекторів.</summary>
    public static (string PrivatePem, string PublicPem) GenerateKeyPair()
    {
        using var rsa = RSA.Create(3072);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }
}
