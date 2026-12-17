using System.Text;

namespace Otium.Engine;

/// <summary>
/// ares's settings file (settings.bml), read and changed in place. The file is BML as ares writes it (ares v148,
/// nall/string/markup/bml.hpp): one node a line, two spaces of indent for each level, "Name: value", or the name alone
/// when the value is empty. A path such as "Video/Driver" names a node and its parents.
///
/// ares reads only the nodes that are there and keeps its own defaults for the rest (desktop-ui/settings/settings.cpp),
/// and at a clean exit it writes the whole file back. So Roda can begin with an empty file and set only what it needs.
/// </summary>
public sealed class AresSettingsFile
{
    sealed class Node(string name)
    {
        public string Name { get; } = name;
        public string Value { get; set; } = "";
        public List<Node> Children { get; } = [];
        public Node? Child(string name) => Children.Find(c => c.Name == name);
    }

    readonly Node root = new("");

    /// <summary>An empty file.</summary>
    public AresSettingsFile() { }

    /// <summary>Reads a file's text. Lines that are not BML as ares writes it are left out.</summary>
    public static AresSettingsFile Parse(string text)
    {
        var file = new AresSettingsFile();
        var stack = new List<Node> { file.root };
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Trim().Length == 0) continue;
            int spaces = raw.Length - raw.TrimStart(' ').Length;
            if (spaces % 2 != 0) continue;
            int depth = spaces / 2;
            if (depth > stack.Count - 1) continue;

            string line = raw[spaces..];
            int colon = line.IndexOf(':');
            string name = colon < 0 ? line.TrimEnd() : line[..colon];
            string value = colon < 0 ? "" : line[(colon + 1)..];
            if (value.StartsWith(' ')) value = value[1..];
            if (name.Length == 0) continue;

            var node = new Node(name) { Value = value };
            stack.RemoveRange(depth + 1, stack.Count - depth - 1);
            stack[depth].Children.Add(node);
            stack.Add(node);
        }
        return file;
    }

    /// <summary>Reads the file, or begins an empty one when there is none.</summary>
    public static AresSettingsFile Load(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : new AresSettingsFile();

    /// <summary>The value at a path, or null when the node is not there.</summary>
    public string? Get(string path)
    {
        var node = root;
        foreach (var part in Split(path))
        {
            node = node.Child(part);
            if (node is null) return null;
        }
        return node.Value;
    }

    /// <summary>Sets the value at a path, making the node and its parents when they are not there.</summary>
    public void Set(string path, string value)
    {
        if (value.Contains('\n')) throw new ArgumentException("A value in ares's settings is one line.", nameof(value));
        var node = root;
        foreach (var part in Split(path))
        {
            var child = node.Child(part);
            if (child is null)
            {
                child = new Node(part);
                node.Children.Add(child);
            }
            node = child;
        }
        node.Value = value;
    }

    /// <summary>Takes the node at a path out, so ares uses its own default again. Nothing happens when it is not there.</summary>
    public void Remove(string path)
    {
        var parts = Split(path);
        var parent = root;
        foreach (var part in parts[..^1])
        {
            parent = parent.Child(part);
            if (parent is null) return;
        }
        parent.Children.RemoveAll(c => c.Name == parts[^1]);
    }

    /// <summary>The file's text, as ares writes it.</summary>
    public override string ToString()
    {
        var text = new StringBuilder();
        foreach (var child in root.Children) Write(child, 0, text);
        return text.ToString();
    }

    /// <summary>Writes the file, making its folder first: ares does not, and does not start without it.</summary>
    public void Save(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null) Directory.CreateDirectory(folder);
        File.WriteAllText(path, ToString(), new UTF8Encoding(false));
    }

    static void Write(Node node, int depth, StringBuilder text)
    {
        text.Append(' ', depth * 2).Append(node.Name);
        if (node.Value.Length > 0) text.Append(": ").Append(node.Value);
        text.Append('\n');
        foreach (var child in node.Children) Write(child, depth + 1, text);
    }

    static string[] Split(string path)
    {
        var parts = path.Split('/');
        if (parts.Any(p => p.Length == 0 || p.Contains(':') || p.Contains(' ')))
            throw new ArgumentException($"'{path}' is not a path in ares's settings.", nameof(path));
        return parts;
    }
}
