using System;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Waylith.Graphics.Textures;

static class Decode
{
    static void Main(string[] args)
    {
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var file = Path.Combine(args[1], name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        Run(args[0]);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string folder)
    {
        foreach (var path in Directory.GetFiles(folder, "*.split"))
        {
            if (!DdsFile.TryJoin(File.ReadAllBytes(path), out var buffer, out int length))
                throw new InvalidDataException(path);
            try
            {
                using var output = File.Create(Path.ChangeExtension(path, ".dds"));
                output.Write(buffer, 0, length);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
