namespace WindowsOptimizer.App.Services;

using System.IO;

public sealed record DiskNode(string Path, bool IsFolder, long Size, IReadOnlyList<DiskNode> Children)
{
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
    public string SizeText => ViewModels.AppSize.Format(Size);
}

/// <summary>Adds up folder sizes. Read only.</summary>
public static class DiskUsage
{
    // Cloud files that are not downloaded take no space here
    private const FileAttributes CloudOnly = (FileAttributes)0x400000 | FileAttributes.Offline;

    /// <summary>Children are the folders and files of at least <paramref name="smallest"/> bytes, biggest first.</summary>
    // shortcut: hard links (WinSxS) count once per name, and this is much slower than reading the NTFS file table.
    public static DiskNode Scan(string root, long smallest = 10 * 1024 * 1024)
    {
        long size = 0;
        var children = new List<DiskNode>();
        try
        {
            foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                DiskNode node;
                if (entry is DirectoryInfo dir)
                {
                    if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; // junctions lead elsewhere and can loop
                    node = Scan(dir.FullName, smallest);
                }
                else
                {
                    var file = (FileInfo)entry;
                    node = new DiskNode(file.FullName, false, (file.Attributes & CloudOnly) != 0 ? 0 : file.Length, Array.Empty<DiskNode>());
                }
                size += node.Size;
                if (node.Size >= smallest) children.Add(node);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* gone or locked: counts what was read */ }
        children.Sort((a, b) => b.Size.CompareTo(a.Size));
        return new DiskNode(root, true, size, children);
    }
}
