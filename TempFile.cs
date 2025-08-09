namespace ChessTitansToPGN
{
    public sealed class TempFile : IDisposable
    {
        public string Path { get; }
        private readonly bool _deleteOnDispose;

        public TempFile(string extension = ".tmp", bool deleteOnDispose = true)
        {
            _deleteOnDispose = deleteOnDispose;
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"{Guid.NewGuid()}{extension}");
        }

        public void Dispose()
        {
            if (_deleteOnDispose)
            {
                try
                {
                    if (System.IO.File.Exists(Path))
                    {
                        System.IO.File.Delete(Path);
                    }
                }
                catch (IOException)
                {
                    // Log if needed, but don't throw in Dispose
                }
            }
        }

        public static TempFile CreateFromStream(Stream stream, string extension = ".tmp")
        {
            var tempFile = new TempFile(extension);
            try
            {
                using (var fileStream = new FileStream(tempFile.Path, FileMode.Create, FileAccess.Write))
                {
                    stream.CopyTo(fileStream);
                }
                return tempFile;
            }
            catch
            {
                tempFile.Dispose();
                throw;
            }
        }
    }
}
