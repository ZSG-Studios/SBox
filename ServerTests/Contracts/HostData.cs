namespace Sandbox
{
    static class FileSystem
    {
        internal static readonly MemoryData Data = new();
    }
    sealed partial class MemoryData : Dictionary<string,string>
    {
        internal string FailedProbe { get; set; }
        internal bool FileExists(string path) => path == FailedProbe
            ? throw new System.IO.IOException("private_probe_detail") : ContainsKey(path);
        internal string FailedRead { get; set; }
        partial void OnRead(string path);
        internal string ReadAllText(string path)
        {
            OnRead(path);
            return path == FailedRead
                ? throw new System.IO.IOException("simulated storage error") : this[path];
        }
        internal void CreateDirectory(string path) => throw new Exception("Unexpected directory creation");
#if JOB_SPAWNS
        internal System.IO.Stream OpenWrite(string path, System.IO.FileMode mode) => throw new Exception("Unexpected settings write");
#endif
        internal void WriteAllText(string path, string text) => throw new Exception("Unexpected settings write");
    }
}
