namespace LicenseLock.Core;

/// <summary>The files a scan will read: restore graphs and legacy packages.config files.</summary>
internal sealed record ScanSources(IReadOnlyList<string> AssetsFiles, IReadOnlyList<string> PackagesConfigs);
