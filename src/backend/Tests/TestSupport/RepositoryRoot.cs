namespace KuyumSmart.Tests.TestSupport;

/// <summary>The repository the tests were built from, for a test that reads its sources or shipped files.</summary>
internal static class RepositoryRoot
{
    /// <summary>Walks up from the test assembly to the one directory holding <c>src/backend/Api</c>, so the path
    /// survives whatever bin/Debug/net10.0 depth the runner uses.</summary>
    public static string Path
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(System.IO.Path.Combine(dir.FullName, "src", "backend", "Api")))
                dir = dir.Parent;

            return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root.");
        }
    }
}
