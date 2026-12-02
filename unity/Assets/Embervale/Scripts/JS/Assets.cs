// Game files (models, pictures, json). In Unity they live in Assets/Embervale/Resources and are read through
// Resources.Load; tests plug in a plain file reader. Pure C#.
using System;

namespace Embervale
{
    public static class Assets
    {
        /// <summary>path is relative to Resources, without the final ".bytes" (for example "Models/ai/wolf.glb"). Returns null when missing.</summary>
        public static Func<string, byte[]> readBytes = (p) => null;
        public static Func<string, string> readText = (p) => null;
        public static byte[] bytes(string path) { return readBytes(path); }
        public static string text(string path) { return readText(path); }
        public static bool exists(string path) { return readBytes(path) != null; }
    }
}
