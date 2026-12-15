// Quel che CorbolFile mette nella finestra comune delle impostazioni dell'assistente (CorbolAiForm.cs, uguale in tutte le
// app Corbol): il testo introduttivo, le sue opzioni, settings.txt e il suo assistente locale.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Corbol;

namespace CorbolFile
{
    static class AiSettingsForm
    {
        public static void ShowFor(IWin32Window owner) { AiSettingsWindow.ShowFor(owner, Host()); }

        static AiFormHost Host()
        {
            var h = new AiFormHost
            {
                App = "CorbolFile",
                Intro = L.T("L'assistente legge le tue richieste e propone le operazioni sui file; CorbolFile te le mostra e le esegue solo dopo la tua conferma. All'assistente vanno il testo, il percorso della cartella aperta, i nomi, le dimensioni e le date dei file che contiene e, se lo permetti, l'inizio dei file di testo selezionati. Con Claude Code, se lo permetti, può anche cercare su internet.",
                             "The assistant reads your requests and proposes file operations; CorbolFile shows them to you and runs them only after you confirm. The assistant gets your text, the path of the open folder, the names, sizes and dates of the files in it and, if you allow it, the beginning of the selected text files. With Claude Code, if you allow it, it can also search the internet."),
                EnableText = L.T("Usa l'assistente IA in CorbolFile", "Use the AI assistant in CorbolFile"),
                DefaultEnabled = true, DefaultProvider = AiSettings.ClaudeCode, DefaultEffort = "",
                Get = k => Settings.Get(k, (string)null), Set = (k, v) => Settings.Set(k, v), Remove = Settings.Remove, Save = Settings.Save,
                Protect = Secret.Protect, Unprotect = Secret.Unprotect,
                Anon = () => AiSettings.Anon,
                Local = new LocalHost(),
                LocalNote = L.T("Ministral 3 (Mistral AI) o Qwen3.5 (Alibaba) con llama.cpp. Più lento e meno preciso di Claude: va bene per richieste semplici. Serve un PC con almeno 16 GB di RAM.",
                             "Ministral 3 (Mistral AI) or Qwen3.5 (Alibaba) with llama.cpp. Slower and less precise than Claude: fine for simple requests. Needs a PC with at least 16 GB of RAM.")
            };
            h.Options.Add(new AiOption
            {
                Text = L.T("Fai leggere all'assistente i file di testo selezionati",
                             "Let the assistant read the selected text files"),
                Note = L.T("Solo l'inizio (fino a 16 KB) di al massimo 5 file selezionati: per riassumerli o rinominarli in base al contenuto.",
                             "Only the beginning (up to 16 KB) of at most 5 selected files: to summarise them or rename them by content."),
                Get = () => AiSettings.SendImage, Set = v => AiSettings.SendImage = v
            });
            return h;
        }
    }

    // Il catalogo e il llama-server di CorbolFile (AiLocal.cs) visti dalla finestra comune
    sealed class LocalHost : AiLocalHost
    {
        // uno solo per tutta l'app: uno scaricamento fermato deve finire prima che ne parta un altro
        static readonly AiDownloader dl = new AiDownloader();
        static LocalHost current;

        static LocalHost()
        {
            dl.Progress += st =>
            {
                var h = current != null ? current.Progress : null;
                if (h != null) h(new AiLocalProgress { Text = st.Text, Error = st.Error, Done = st.Done, Total = st.Total, Finished = st.Finished });
            };
        }

        public LocalHost()
        {
            current = this;
            DefaultModel = AiCatalog.Recommended().Id;
        }

        static string Variant(bool gpu) { return gpu ? "vulkan" : "cpu"; }

        public override AiLocalModel[] Models()
        {
            var rec = AiCatalog.Recommended();
            return AiCatalog.Models.Select(m => new AiLocalModel
            {
                Id = m.Id, Name = m.Name, Size = m.TotalSize, Info = null, Why = AiCatalog.Unsuitable(m), Recommended = m == rec
            }).ToArray();
        }

        // null per un file .gguf dell'utente: non c'è niente da scaricare
        static AiModel Catalog(string id) { return IsOwnFile(id) ? null : AiCatalog.Find(id); }

        public override long ModelMissing(string id)
        {
            var m = Catalog(id);
            return m == null ? 0 : AiDownloader.ModelMissingBytes(m);
        }
        public override bool EngineReady(bool gpu) { return AiDownloader.LlamaReady(Variant(gpu)); }
        public override long EngineSize(bool gpu) { return AiDownloader.LlamaSize(Variant(gpu)); }
        public override string SharedFrom(string id, bool gpu) { return AiDownloader.LlamaFromOtherApp(Variant(gpu)) ?? AiDownloader.LlamaFromOtherApp("cpu"); }
        public override long UsedBytes() { return AiDownloader.UsedBytes(); }
        public override void RemoveAll() { AiDownloader.RemoveAll(); }
        public override bool Busy { get { return dl.Busy; } }
        public override void Start(string id, bool gpu) { dl.Start(Catalog(id), Variant(gpu)); }
        public override void Cancel() { dl.Cancel(); }
        public override IAiEngine Engine { get { return LocalAi.Instance; } }
        public override void Stop() { LocalAi.Instance.Stop(); }
        public override double MeasureSpeed(bool gpu, CancellationToken cancel) { return LocalAi.Instance.MeasureSpeed(gpu, cancel); }
    }
}
