// =============================================================================
// MedLink LIS Analyzer Connector — CLI-команди каналу оновлень: gen-update-key, sign-package, rollback-update.
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
using System.Text.Json;
using MedLink.LabConnector.Cli;

namespace MedLink.LabConnector.Update;

public static class UpdateCommands
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static int GenerateKey(CommandLine cli)
    {
        var dir = cli.Get("out") ?? ".";
        Directory.CreateDirectory(dir);
        var (priv, pub) = PackageSigner.GenerateKeyPair();
        File.WriteAllText(Path.Combine(dir, "update-private.pem"), priv);
        File.WriteAllText(Path.Combine(dir, "update-public.pem"), pub);
        Console.WriteLine($"Ключі записано в {Path.GetFullPath(dir)}. Закритий ключ (update-private.pem) зберігайте лише в розробника; " +
                          "відкритий вкажіть у налаштуванні коннектора Update:PublicKeyFile.");
        return 0;
    }

    public static int SignPackage(CommandLine cli)
    {
        var zip = cli.Get("zip") ?? throw new ArgumentException("Потрібен --zip");
        var version = cli.Get("version") ?? throw new ArgumentException("Потрібен --version");
        var key = cli.Get("key") ?? throw new ArgumentException("Потрібен --key (закритий ключ PEM)");
        var outDir = Path.Combine(cli.Get("out") ?? ".", version);
        Directory.CreateDirectory(outDir);
        var manifest = PackageSigner.Sign(zip, version, File.ReadAllText(key), cli.Get("notes"));
        File.Copy(zip, Path.Combine(outDir, manifest.FileName), true);
        File.WriteAllText(Path.Combine(outDir, "manifest.json"), JsonSerializer.Serialize(manifest, Json));
        Console.WriteLine($"Підписано: {Path.Combine(outDir, "manifest.json")} (sha256 {manifest.Sha256[..12]}…). Скопіюйте каталог {version} у Lab:ConnectorUpdateDir сервера ЛІС.");
        return 0;
    }

    public static int Rollback(CommandLine cli)
    {
        var dataDir = cli.Get("data-dir") ?? "data";
        var installDir = cli.Get("install-dir") ?? AppContext.BaseDirectory;
        var res = UpdateApplier.Rollback(installDir, Path.Combine(dataDir, "update", "backup"));
        Console.WriteLine(res.Message);
        if (res.Ok) File.WriteAllText(Path.Combine(dataDir, "update", "status.txt"), "ROLLED_BACK: " + res.Message);
        return res.Ok ? 0 : 1;
    }
}
