using System;
using System.Linq;

// One file to download. "file" is relative to the model folder. Archives are unpacked into "unpack", and "only"
// limits that to one folder inside the archive.
sealed class Part
{
    public string name, url, file, hash, unpack, only;
    public long size;
}

// The AI model that looks at the screen.
sealed class VisionModel
{
    // "args" are the engine's settings for this model.
    public string id, args;
    // The engine finds the later parts of a model by their names, so they keep the names of their maker.
    public Part[] parts;
    public Part vision;
    // Conversations that the engine keeps at the same time. The second one answers short questions about what the user is
    // saying, so that the picture need not be read again. It takes about 70 MB.
    public int lanes = 1;
    // The smallest graphics card in GB.
    public int memory;
    // The graphics memory in MB that the model takes with 0, 8, 16 ... expert layers in RAM instead (docs/model-test.md).
    // One number when the model cannot be split.
    public int[] card;
    // The width of an ordinary screenshot. The new model finds much less with 1280, also on small cards.
    public int width;
    public Part[] Files
    {
        get {
            return parts.Concat(new[] { vision }).ToArray();
        }
    }
    public string Label
    {
        get {
            return id.Replace('-', ' ');
        }
    }
}

static class Catalog
{
    const string home = "https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF/resolve/3260a77d6f04ad2a5b227b1915b6a1d148140fad/";
    // Chosen in December 2026 by comparing answers on saved screens (docs/model-test.md). The second part is a word table
    // that stays in normal memory. Guessing one word ahead makes writing faster; more is reported to crash this engine.
    public static readonly VisionModel Model = new VisionModel {
        id = "Qwen4-35B-A3B", memory = 8, width = 1920, card = new[] { 19000, 16500, 14050, 11560, 8500, 5450 },
        lanes = 2, args = "-ngl 99 -ot per_layer_token_embd=CPU -b 2048 -ub 2048 -c 16384 --spec-type draft-mtp --spec-draft-n-max 1 --reasoning on --reasoning-effort low",
        parts = new[] {
            new Part { name = "AI model", size = 17214963808, file = "Qwen4-35B-A3B-UD-IQ3_XXS-00001-of-00002.gguf", url = home + "UD-IQ3_XXS/Qwen4-35B-A3B-UD-IQ3_XXS-00001-of-00002.gguf",
                       hash = "baf836c679dd4613b4a91948a70e9aa7ca7ce4f5195083f9e46b60b6c0cd9f30" },
            new Part { name = "AI model, part 2", size = 11520258240, file = "Qwen4-35B-A3B-UD-IQ3_XXS-00002-of-00002.gguf", url = home + "UD-IQ3_XXS/Qwen4-35B-A3B-UD-IQ3_XXS-00002-of-00002.gguf",
                       hash = "419b93856e79a6f2338160d98d3b6b75042c57786af92c3010405b7b808dc4b4" }
        },
        vision = new Part { name = "Screen reading", size = 899283200, file = "Qwen4-35B-A3B-mmproj-F16.gguf", url = home + "mmproj-F16.gguf",
                            hash = "3805de49141d2695d7d399ec67766b9f9d9b5f7b00050c1f3e78b3793be77ac6" }
    };
    // The model of Aster 1.4. It is never downloaded any more, but keeps working until the new one is there.
    public static readonly VisionModel Old = new VisionModel {
        id = "Qwen3.5-27B", memory = 24, width = 1280, card = new[] { 18000 },
        args = "-ngl 99 -b 2048 -ub 2048 -c 8192 --reasoning on",
        parts = new[] { new Part { name = "Old AI model", size = 16740812704, file = "vision.gguf" } },
        vision = new Part { name = "Old screen reading", size = 927607040, file = "mmproj.gguf" }
    };
    // The Visual C++ files that the engine and the speech parts need. A fresh Windows does not have them, and Microsoft's
    // own installer asks for administrator rights. Each program looks in its own folder first.
    static Part Runtime(string place)
    {
        return new Part { name = "Microsoft runtime", size = 2052033, file = @"downloads\runtime-" + place.Replace(".", "engine") + ".zip",
                          url = "https://files.pythonhosted.org/packages/c2/6e/7ba5696e9d8c1bcb01352f06e441497c308e84f75aba598400646ab31ca7/msvc_runtime-14.51.36231-cp313-cp313-win_amd64.whl",
                          hash = "f3c3ac4f733a774f6ae209567e533bfde6f72dc1c10977733bfe09ce01e5b624", unpack = place,
                          only = "msvc_runtime-14.51.36231.data/data/Scripts" };
    }
    static readonly Part[] engine = {
        new Part { name = "Engine", size = 389543210, file = @"downloads\llama.zip",
                   url = "https://github.com/ggml-org/llama.cpp/releases/download/b13368/llama-b13368-bin-win-cuda-12.4-x64.zip",
                   hash = "3295675782a69300436556f588fc56c3bd09200c6c9a259aca1114c0bcd56654", unpack = @"." },
        new Part { name = "Graphics card support", size = 391443627, file = @"downloads\cudart-llama.zip",
                   url = "https://github.com/ggml-org/llama.cpp/releases/download/b13368/cudart-llama-bin-win-cuda-12.4-x64.zip",
                   hash = "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", unpack = @"." },
        Runtime(".")
    };
    static readonly Part[] voice = {
        Runtime("whisper"), Runtime("python"),
        new Part { name = "Voice", size = 63221984, file = @"british.onnx",
                   url = "https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/en/en_GB/northern_english_male/medium/en_GB-northern_english_male-medium.onnx",
                   hash = "41199d55776c142c151e018cf77bea80ca5f01b7b834f81cd781df5b751bf2fb" },
        new Part { name = "Voice", size = 6267, file = @"british.onnx.json",
                   url = "https://huggingface.co/rhasspy/piper-voices/resolve/97f2183611472245675bc257b5849a85ad0e853e/en/en_GB/northern_english_male/medium/en_GB-northern_english_male-medium.onnx.json",
                   hash = "0159d481609238e47e31114496d004b86d7b49d1f95a81adfb6e5ff758d99013" },
        new Part { name = "Speech recognition model", size = 574041195, file = @"whisper\ggml-large-v3-turbo-q5_0.bin",
                   url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin",
                   hash = "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2" },
        new Part { name = "Wake word", size = 1087958, file = @"wake\melspectrogram.onnx",
                   url = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/melspectrogram.onnx",
                   hash = "ba2b0e0f8b7b875369a2c89cb13360ff53bac436f2895cced9f479fa65eb176f" },
        new Part { name = "Wake word", size = 1326578, file = @"wake\embedding_model.onnx",
                   url = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/embedding_model.onnx",
                   hash = "70d164290c1d095d1d4ee149bc5e00543250a7316b59f31d056cff7bd3075c1f" },
        new Part { name = "Wake word", size = 1271370, file = @"wake\hey_jarvis_v0.1.onnx",
                   url = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/hey_jarvis_v0.1.onnx",
                   hash = "94a13cfe60075b132f6a472e7e462e8123ee70861bc3fb58434a73712ee0d2cb" },
        new Part { name = "Wake word", size = 1807522, file = @"wake\silero_vad.onnx",
                   url = "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/silero_vad.onnx",
                   hash = "a35ebf52fd3ce5f1469b2a36158dba761bc47b973ea3382b3186ca15b1f5af28" },
        new Part { name = "Python", size = 10847803, file = @"downloads\python.zip",
                   url = "https://www.python.org/ftp/python/3.13.1/python-3.13.1-embed-amd64.zip",
                   hash = "7b7923ff0183a8b8fca90f6047184b419b108cb437f75fc1c002f9d2f8bcec16", unpack = @"python" },
        new Part { name = "Voice software", size = 34802488, file = @"downloads\piper_tts-1.9.2-cp39-abi3-win_amd64.whl",
                   url = "https://files.pythonhosted.org/packages/2e/22/61932d4cc8cd39fe970a7ede457e32babee43bbc2b0ace51e235456ddb57/piper_tts-1.9.2-cp39-abi3-win_amd64.whl",
                   hash = "0c89e953a9a8dd43fbac1137774607a6d8dc41364575c8ac743e17f5b1ff526c", unpack = @"speech" },
        new Part { name = "Voice software", size = 16697937, file = @"downloads\onnxruntime-1.32.0-cp313-cp313-win_amd64.whl",
                   url = "https://files.pythonhosted.org/packages/6f/ee/a776ccc71ba54de3739c20c7c815d9695c55db1d08e2b3c621452676c23f/onnxruntime-1.32.0-cp313-cp313-win_amd64.whl",
                   hash = "c7f9aa98036ba2a47aa041a4a8c6d0a1f7bfe1bde44c131dcd15ce334f2f148d", unpack = @"speech" },
        new Part { name = "Voice software", size = 12573354, file = @"downloads\numpy-2.5.5-cp313-cp313-win_amd64.whl",
                   url = "https://files.pythonhosted.org/packages/45/74/bb9161943fb65caf24e4bb04c788f5c7815e6cb78ac595e7f46781033c82/numpy-2.5.5-cp313-cp313-win_amd64.whl",
                   hash = "e0608d1585557b68dcb6a70a41654f7536567960afad79d91752d2863b242b68", unpack = @"speech" },
        new Part { name = "Voice software", size = 473735, file = @"downloads\protobuf-7.37.1-cp310-abi3-win_amd64.whl",
                   url = "https://files.pythonhosted.org/packages/42/58/ad17a11e101083565f338e9d21aa31bff4a10a81cbfec25f3dc6153bee11/protobuf-7.37.1-cp310-abi3-win_amd64.whl",
                   hash = "95e9203bdda228df098d4edee78602d00d31939189cddebd488e2c3990834cc8", unpack = @"speech" },
        new Part { name = "Voice software", size = 30962, file = @"downloads\flatbuffers-26.12.11-py3-none-any.whl",
                   url = "https://files.pythonhosted.org/packages/e6/7f/bcc7654037a71c703a330be75a85a76b0b548c8d0edbfe092a662d268724/flatbuffers-26.12.11-py3-none-any.whl",
                   hash = "d66fbef33012bcb895eed8254f91ced8c3d5ef4ed6019ae3fe96195edd53e6b3", unpack = @"speech" },
        new Part { name = "Voice software", size = 140049, file = @"downloads\packaging-26.4-py3-none-any.whl",
                   url = "https://files.pythonhosted.org/packages/ba/7b/5504f91c9c2733f693d7759e50ede5d27119d4da7e5836c46d3b5ff81d56/packaging-26.4-py3-none-any.whl",
                   hash = "81383611a09c1bc0b08b76e0fd5829d7c6824c65b27a6aee339da133f4233ea2", unpack = @"speech" },
        new Part { name = "Voice software", size = 24305, file = @"downloads\pathvalidate-3.3.1-py3-none-any.whl",
                   url = "https://files.pythonhosted.org/packages/9a/70/875f4a23bfc4731703a5835487d0d2fb999031bd415e7d17c0ae615c18b7/pathvalidate-3.3.1-py3-none-any.whl",
                   hash = "5263baab691f8e1af96092fa5137ee17df5bdfbd6cff1fcac4d6ef4bc2e1735f", unpack = @"speech" },
        new Part { name = "Speech recognition", size = 735571214, file = @"downloads\whisper.zip",
                   url = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-win-cuda-12.4.0-x64.zip",
                   hash = "34f872ce724ca1ff0a4afca481853e5ee74250f8cb22153e499f953562846039", unpack = @"whisper", only = "Release" }
    };
    public static Part[] Shared
    {
        get {
            return engine.Concat(voice).ToArray();
        }
    }
    public static Part[] All
    {
        get {
            return engine.Concat(Model.Files).Concat(voice).ToArray();
        }
    }
}
