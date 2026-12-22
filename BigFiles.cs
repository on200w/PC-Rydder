namespace PCRydder;

public static class BigFiles
{
    const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000; // OneDrive-filer som bare ligger i skyen

    /// <summary>Finner de største filene under en mappe. Leser bare, sletter aldri noe.</summary>
    public static List<FileInfo> Find(string root, int count, CancellationToken cancel)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        var top = new PriorityQueue<FileInfo, long>();
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(root)]);
        while (pending.TryPop(out var dir))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                foreach (var entry in dir.EnumerateFileSystemInfos("*", options))
                {
                    if (entry is DirectoryInfo sub)
                    {
                        if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint) || sub.LinkTarget is null) pending.Push(sub);
                    }
                    else if (entry is FileInfo f && (f.Attributes & (RecallOnDataAccess | FileAttributes.Offline)) == 0)
                    {
                        top.Enqueue(f, f.Length);
                        if (top.Count > count) top.Dequeue();
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [.. top.UnorderedItems.OrderByDescending(x => x.Priority).Select(x => x.Element)];
    }
}
