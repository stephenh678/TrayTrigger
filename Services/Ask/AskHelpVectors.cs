using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// The matching model's vectors for Help's passages (every section in pieces of about 40 words, so all of Help is read),
/// worked out once (a few seconds, in the background) and kept in the local data folder
/// until Help or the model changes: the file starts with a hash of what was embedded, and a file that doesn't match is
/// worked out again. Only Help's text goes in it, nothing typed.
/// </summary>
internal static class AskHelpVectors
{
    internal const string FileName = "ask-help-vectors.bin";

    /// <summary>The file's layout; a different one is worked out again.</summary>
    private const string Layout = "passages-2";

    /// <summary>What the model reads for a passage: where it is (topic and heading), then the passage.</summary>
    internal static string TextOf(AskHelpSection s, string passage) =>
        (s.Heading.Length > 0 ? $"{s.TopicTitle}. {s.Heading}. " : s.TopicTitle + ". ") + passage;

    /// <summary>
    /// Every passage of every section, with the sentence it starts at, then the section's questions written ahead of time
    /// (<see cref="AskQuestions"/>), each on its own from the section's start: the model compares question with question.
    /// </summary>
    internal static List<(string Link, int Start, string Text)> Texts(IReadOnlyList<AskHelpSection> sections) =>
        sections.SelectMany(s => AskHelp.Passages(s).Select(p => (s.Link, p.Start, TextOf(s, p.Text)))
            .Concat(AskQuestions.For(s.Link).Select(q => (s.Link, 0, q)))).ToList();

    internal static List<(string Link, int Start, float[] Vector)> Load(string localFolder, AskModel model, IReadOnlyList<AskHelpSection> sections)
    {
        var texts = Texts(sections);
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Layout + "\n" + AskModel.Tag + "\n"
            + string.Join("\n", texts.Select(t => t.Link + "\t" + t.Start + "\t" + t.Text)))));
        string path = Path.Combine(localFolder, FileName);
        try
        {
            if (File.Exists(path))
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                if (reader.ReadString() == key)
                {
                    int count = reader.ReadInt32(), size = reader.ReadInt32();
                    var read = new List<(string, int, float[])>(count);
                    for (int i = 0; i < count; i++)
                    {
                        string link = reader.ReadString();
                        int start = reader.ReadInt32();
                        var vector = new float[size];
                        for (int j = 0; j < size; j++) vector[j] = reader.ReadSingle();
                        read.Add((link, start, vector));
                    }
                    return read;
                }
            }
        }
        catch (Exception ex)
        {
            // A damaged file of any kind is worked out again and replaced, never a reason for the model not to load.
            LoggingService.Swallowed("Ask", ex, "reading the Help vectors; working them out again");
        }

        var made = texts.Select(t => (t.Link, t.Start, Vector: model.EmbedStored(t.Text))).ToList();
        try
        {
            Directory.CreateDirectory(localFolder);
            string temp = path + ".tmp";
            using (var writer = new BinaryWriter(File.Create(temp)))
            {
                writer.Write(key);
                writer.Write(made.Count);
                writer.Write(made.Count > 0 ? made[0].Vector.Length : 0);
                foreach (var (link, start, vector) in made)
                {
                    writer.Write(link);
                    writer.Write(start);
                    foreach (float f in vector) writer.Write(f);
                }
            }
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggingService.Swallowed("Ask", ex, "keeping the Help vectors");
        }
        return made;
    }
}
