using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Smart Search's matching model: mdbr-leaf-ir (MongoDB,
/// 2025, Apache 2.0), a small sentence-embedding model run on this PC with ONNX Runtime. It turns a sentence into
/// numbers so that sentences meaning the same thing land close together. Smart Search uses it only to compare what was
/// typed with phrasings and Help it already has, when its own words found nothing close; the nearest are offered as
/// "Did you mean". It writes nothing and runs nothing.
/// <para>
/// mdbr-leaf-ir is aligned to a larger model, snowflake-arctic-embed-m-v1.5 (Apache 2.0): Help's passages and the
/// phrasings are read by that larger model when TrayTrigger is built (<see cref="AskStoredVectors"/>), and only what is
/// typed is read on this PC by the small one. Text the stored numbers don't have (a learned wording) is read by the small model.
/// </para>
/// <para>
/// Its files ship with TrayTrigger, beside TrayTrigger.exe (Models\ask, and Models\ask-mt for the command model). The
/// release build takes them from TrayTrigger's own GitHub releases (tools/Get-AskModels.ps1), and every file is checked
/// against the SHA-256 pinned here, when it is built and before it is used: a file that doesn't match is never loaded.
/// </para>
/// </summary>
internal sealed class AskModel : IDisposable
{
    internal const string ModelFile = "model_quantized.onnx";
    /// <summary>The model's weights, which <see cref="ModelFile"/> names: ONNX Runtime reads them from beside it.</summary>
    internal const string WeightsFile = "model_quantized.onnx_data";
    internal const string VocabFile = "vocab.txt";
    /// <summary>The layer after pooling (384 to 768 numbers), from the model's 2_Dense folder.</summary>
    internal const string DenseFile = "dense.safetensors";

    /// <summary>The files and their checksums: onnx/model_quantized.onnx(_data), vocab.txt and 2_Dense/model.safetensors from MongoDB/mdbr-leaf-ir.</summary>
    internal static readonly (string File, string Sha256, long Bytes)[] Files =
    [
        (VocabFile, "07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3", 231_508),
        (DenseFile, "b3e7c0e1ef65e39a5ef1ca3bc5e4aef5feafb6e204bd161503145ed062f12c69", 1_182_880),
        (ModelFile, "8c08cb4ecc00bad721b117a85738c537ceb9b85b3eedc52d9c6906fddaa55718", 220_597),
        (WeightsFile, "e77ea96a124230e23e5bac8e26c3ffe5410154973d8635673fa0220b06c13f8b", 22_954_752),
    ];

    /// <summary>The matching model (mdbr-leaf-ir): Help, commands, games and Activity.</summary>
    internal static readonly AskModelKind Main = new("mdbr-leaf-ir", "ask", Files, ScaleA, ScaleShift);

    /// <summary>
    /// The command model (mdbr-leaf-mt, MongoDB, 2025, Apache 2.0): trained for "do these two sentences mean the
    /// same", where the matching model is trained to find the passage that answers a question. It matches
    /// what was typed with Smart Search's own wordings and with the wordings the user taught it; Help, games and Activity stay
    /// with the matching model. Its scores are moved onto the matching model's scale, measured on reworded commands and
    /// unrelated questions (2026-12-14: 7 of 11 reworded commands right, against 5).
    /// </summary>
    internal static readonly AskModelKind Commands = new("mdbr-leaf-mt", "ask-mt",
    [
        (VocabFile, "07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3", 231_508),
        (DenseFile, "dfe95933b75110ca0c1650dc0a78f06d0a05a028892ac74ffc5aa3644283f16f", 1_572_952),
        (ModelFile, "2a3541f3f156bc420d593fe8bcde37597980f0780035e6d0fb9b6a2f949d8855", 220_168),
        (WeightsFile, "65dc11dae54946d5c18390e52b0f92ed04215d0965b7f0ea6fef71cf4bfce907", 23_049_984),
    ], 1.110, 0.366);

    /// <summary>
    /// The numbers kept per sentence: the first 256 of the 768 both models give, which they were trained to allow
    /// (Matryoshka), scaled to length 1 again. Smaller stored numbers and less memory, measured as good as all 768.
    /// </summary>
    internal const int Dimensions = 256;

    /// <summary>The model's instruction before what was typed, so it reads it as a question looking for a passage.</summary>
    internal const string QueryPrefix = "Represent this sentence for searching relevant passages: ";

    /// <summary>The most word pieces read: a Help passage with its topic and heading fits.</summary>
    private const int MaxTokens = 128;
    private const int ClsId = 101, SepId = 102;

    /// <summary>
    /// The model's similarities, moved onto the scale Smart Search's cut-offs were set on: questions that have nothing
    /// to do with TrayTrigger and right answers land where they did with the earlier model (two points, measured on
    /// test questions kept apart from the held-out set; docs/ask/score-and-choose.md).
    /// </summary>
    internal const double ScaleA = 2.152, ScaleShift = 0.502;

    /// <summary>What Help's numbers are kept against: the model and the stored numbers. A change in either works them out again.</summary>
    internal static string Tag => Files[3].Sha256 + "|" + AskStoredVectors.Tag;

    private readonly InferenceSession _session;
    /// <summary>
    /// Runs share it; Dispose takes it alone. Smart Search reads Help and the library in the background, and closing the
    /// panel or starting a game lets the model go meanwhile: ONNX Runtime crashes the whole process (0xc0000005) when a
    /// session is disposed under a run, so Dispose waits for the run in progress and later runs are refused.
    /// </summary>
    private readonly ReaderWriterLockSlim _gate = new();
    private bool _disposed;
    private readonly BertTokenizer _tokenizer;
    private readonly bool _typeIds;
    private readonly bool _cls;
    private readonly float[,]? _denseWeight;
    private readonly float[]? _denseBias;
    private AskModelKind _kind = Main;

    private AskModel(InferenceSession session, BertTokenizer tokenizer, bool cls, float[,]? denseWeight, float[]? denseBias)
    {
        _session = session;
        _tokenizer = tokenizer;
        _typeIds = session.InputMetadata.ContainsKey("token_type_ids");
        _cls = cls;
        _denseWeight = denseWeight;
        _denseBias = denseBias;
    }

    /// <summary>Where the model's files are: beside the exe, in Models\ask or Models\ask-mt.</summary>
    internal static string Folder(AskModelKind? kind = null) => Path.Combine(AppContext.BaseDirectory, "Models", (kind ?? Main).ExeFolder);

    /// <summary>The model's folder when every file is there with its pinned checksum, or null.</summary>
    internal static string? FindVerified(AskModelKind? kind = null) =>
        AllMatch(Folder(kind), kind ?? Main) ? Folder(kind) : null;

    private static bool AllMatch(string folder, AskModelKind kind) => kind.Files.All(f => Matches(Path.Combine(folder, f.File), f.Sha256));

    /// <summary>Each file's checksum, worked out once and again only when its size or time changes: Settings asks often.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Length, DateTime WrittenUtc, string Sha256)> Checked =
        new(StringComparer.OrdinalIgnoreCase);

    internal static bool Matches(string path, string sha256)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return false;
            if (!Checked.TryGetValue(path, out var known) || known.Length != file.Length || known.WrittenUtc != file.LastWriteTimeUtc)
            {
                using var stream = file.OpenRead();
                known = (file.Length, file.LastWriteTimeUtc, Convert.ToHexString(SHA256.HashData(stream)));
                Checked[path] = known;
            }
            return known.Sha256.Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, $"checking {Path.GetFileName(path)}");
            return false;
        }
    }


    /// <summary>Loads the model from a verified folder. Throws when ONNX Runtime can't load it.</summary>
    internal static AskModel Load(string folder)
    {
        var (weight, bias) = ReadDense(Path.Combine(folder, DenseFile));
        return Open(Path.Combine(folder, ModelFile), Path.Combine(folder, VocabFile), cls: false, weight, bias);
    }

    /// <summary>The command model (mdbr-leaf-mt): mean pooling and its dense layer, as the matching model.</summary>
    internal static AskModel LoadCommands(string folder)
    {
        var model = Load(folder);
        model._kind = Commands;
        return model;
    }

    /// <summary>How alike two sentences are, on the scale Smart Search's cut-offs use, for this model's own numbers.</summary>
    internal double Score(float[] a, float[] b)
    {
        double dot = 0;
        for (int d = 0; d < a.Length; d++) dot += a[d] * b[d];
        return _kind.ScaleA * dot - _kind.ScaleShift;
    }

    /// <summary>
    /// The larger model the small one is aligned to (snowflake-arctic-embed-m-v1.5: CLS pooling, no layer after it), for
    /// working out <see cref="AskStoredVectors"/> while TrayTrigger is built. Never on a user's PC.
    /// </summary>
    internal static AskModel LoadStoredSide(string modelPath, string vocabPath) => Open(modelPath, vocabPath, cls: true, null, null);

    private static AskModel Open(string modelPath, string vocabPath, bool cls, float[,]? weight, float[]? bias)
    {
        var options = new SessionOptions { IntraOpNumThreads = 1, InterOpNumThreads = 1, GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        var session = new InferenceSession(modelPath, options);
        var tokenizer = BertTokenizer.Create(vocabPath, new BertOptions { LowerCaseBeforeTokenization = true });
        return new AskModel(session, tokenizer, cls, weight, bias);
    }

    /// <summary>A sentence-transformers Dense layer in safetensors: weight [out, in] and bias [out], float32.</summary>
    private static (float[,] Weight, float[] Bias) ReadDense(string path)
    {
        var bytes = File.ReadAllBytes(path);
        int headerLength = checked((int)BitConverter.ToInt64(bytes, 0));
        using var header = System.Text.Json.JsonDocument.Parse(System.Text.Encoding.UTF8.GetString(bytes, 8, headerLength));
        int start = 8 + headerLength;
        float[] Read(string name, out int[] shape)
        {
            var t = header.RootElement.GetProperty(name);
            if (t.GetProperty("dtype").GetString() != "F32") throw new InvalidDataException("The dense layer isn't float32.");
            shape = t.GetProperty("shape").EnumerateArray().Select(e => e.GetInt32()).ToArray();
            var offsets = t.GetProperty("data_offsets").EnumerateArray().Select(e => e.GetInt64()).ToArray();
            var values = new float[(offsets[1] - offsets[0]) / 4];
            Buffer.BlockCopy(bytes, start + (int)offsets[0], values, 0, values.Length * 4);
            return values;
        }
        var names = header.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        var w = Read(names.First(n => n.EndsWith("weight", StringComparison.Ordinal)), out var ws);
        var weight = new float[ws[0], ws[1]];
        Buffer.BlockCopy(w, 0, weight, 0, w.Length * 4);
        var bias = names.FirstOrDefault(n => n.EndsWith("bias", StringComparison.Ordinal)) is { } b ? Read(b, out _) : new float[ws[0]];
        return (weight, bias);
    }

    /// <summary>
    /// What was typed, read as a question (with <see cref="QueryPrefix"/>). Help and the phrasings it is compared with
    /// come from <see cref="AskStoredVectors"/>; see <see cref="EmbedStored"/>.
    /// </summary>
    internal float[] EmbedQuery(string text) => Embed(QueryPrefix + text);

    /// <summary>Help or a phrasing: the stored numbers from the larger model, or, for text they don't have, this model's own.</summary>
    internal float[] EmbedStored(string text) => AskStoredVectors.Find(text) ?? Embed(text);

    /// <summary>The sentence's <see cref="Dimensions"/> numbers, scaled to length 1, so a dot product is the cosine.</summary>
    internal float[] Embed(string text)
    {
        var ids = _tokenizer.EncodeToIds(text).ToList();
        if (ids.Count == 0 || ids[0] != ClsId) ids.Insert(0, ClsId);
        if (ids[^1] != SepId) ids.Add(SepId);
        if (ids.Count > MaxTokens) { ids = ids.Take(MaxTokens - 1).ToList(); ids.Add(SepId); }
        int n = ids.Count;
        var inputIds = new DenseTensor<long>(ids.Select(i => (long)i).ToArray(), [1, n]);
        var mask = new DenseTensor<long>(Enumerable.Repeat(1L, n).ToArray(), [1, n]);
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask),
        };
        if (_typeIds) inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[n], [1, n])));

        float[] pooled;
        int width;
        _gate.EnterReadLock();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var results = _session.Run(inputs);
            var hidden = results[0].AsTensor<float>();
            width = hidden.Dimensions[2];
            pooled = new float[width];
            if (_cls)
                for (int d = 0; d < width; d++) pooled[d] = hidden[0, 0, d];
            else
            {
                for (int t = 0; t < n; t++)
                    for (int d = 0; d < width; d++)
                        pooled[d] += hidden[0, t, d];
                for (int d = 0; d < width; d++) pooled[d] /= n;
            }
        }
        finally { _gate.ExitReadLock(); }
        if (_denseWeight != null)
        {
            var projected = new float[_denseWeight.GetLength(0)];
            for (int o = 0; o < projected.Length; o++)
            {
                double sum = _denseBias![o];
                for (int d = 0; d < width; d++) sum += _denseWeight[o, d] * pooled[d];
                projected[o] = (float)sum;
            }
            pooled = projected;
        }
        return Normalized(pooled.AsSpan(0, Dimensions));
    }

    /// <summary>The first <see cref="Dimensions"/> numbers, scaled to length 1.</summary>
    internal static float[] Normalized(ReadOnlySpan<float> values)
    {
        var vector = values.ToArray();
        double length = 0;
        foreach (float v in vector) length += v * v;
        length = Math.Sqrt(length);
        if (length > 0) for (int d = 0; d < vector.Length; d++) vector[d] = (float)(vector[d] / length);
        return vector;
    }

    /// <summary>How alike two sentences are, on the scale Smart Search's cut-offs use (<see cref="ScaleA"/>).</summary>
    internal static double Similarity(float[] a, float[] b)
    {
        double dot = 0;
        for (int d = 0; d < a.Length; d++) dot += a[d] * b[d];
        return ScaleA * dot - ScaleShift;
    }

    public void Dispose()
    {
        _gate.EnterWriteLock();
        try
        {
            if (_disposed) return;
            _disposed = true;
            _session.Dispose();
        }
        finally { _gate.ExitWriteLock(); }
    }
}

/// <summary>One of Smart Search's models: its files, the folder beside the exe they ship in, and its score scale.</summary>
internal sealed record AskModelKind(string Name, string ExeFolder, (string File, string Sha256, long Bytes)[] Files,
    double ScaleA, double ScaleShift);
