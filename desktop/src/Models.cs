using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace SyntunChangeGuard
{
    public sealed class WarningRule
    {
        public string id { get; set; }
        public string text { get; set; }
        public string area { get; set; }
        public string severity { get; set; }
        public WarningRule() { id = Guid.NewGuid().ToString("N"); text = ""; area = ""; severity = "متوسط"; }
    }
    public sealed class Topic
    {
        public string id { get; set; }
        public string name { get; set; }
        public bool enabled { get; set; }
        public List<string> aliases { get; set; }
        public List<string> examples { get; set; }
        public List<WarningRule> warnings { get; set; }
        public Topic()
        {
            id = Guid.NewGuid().ToString("N"); name = ""; enabled = true;
            aliases = new List<string>(); examples = new List<string>(); warnings = new List<WarningRule>();
        }
        public override string ToString() { return name + (enabled ? "" : " (غیرفعال)"); }
    }
    public sealed class Catalog
    {
        public int version { get; set; }
        public double threshold { get; set; }
        public List<Topic> topics { get; set; }
        public Catalog() { version = 1; threshold = .92; topics = new List<Topic>(); }
    }
    public sealed class TopicMatch
    {
        public string topic_id { get; set; }
        public string name { get; set; }
        public string kind { get; set; }
        public double? score { get; set; }
        public string evidence { get; set; }
        public string example { get; set; }
        public bool uncertain { get; set; }
    }
    public sealed class ResultWarning
    {
        public string text { get; set; }
        public string area { get; set; }
        public string severity { get; set; }
        public List<string> topics { get; set; }
        public bool uncertain { get; set; }
    }
    public sealed class AnalysisResult
    {
        public bool ok { get; set; }
        public string error { get; set; }
        public string mode { get; set; }
        public string model_error { get; set; }
        public List<TopicMatch> matches { get; set; }
        public List<ResultWarning> warnings { get; set; }
        public List<string> notices { get; set; }
    }
    internal static class Json
    {
        public static JavaScriptSerializer Serializer()
        { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024, RecursionLimit = 64 }; }
        public static string Write(object value) { return Serializer().Serialize(value); }
        public static T Read<T>(string text) { return Serializer().Deserialize<T>(text); }
        public static T Clone<T>(T value) { return Read<T>(Write(value)); }
    }
    internal sealed class CatalogStore
    {
        public string DirectoryPath { get; private set; }
        public string FilePath { get { return Path.Combine(DirectoryPath, "topics.json"); } }
        public StorageProfile Profile { get; private set; }
        private readonly SharedCatalog shared;
        public CatalogStore(string directory) : this(directory, new StorageProfile()) { }
        public CatalogStore(string directory, StorageProfile settings)
        {
            DirectoryPath = directory; Profile = settings;
            if (settings.IsShared) shared = new SharedCatalog(settings);
        }
        internal Catalog ReadForSwitch(string seedPath)
        { return shared == null ? Load(seedPath) : shared.Read(); }
        public Catalog Load(string seedPath)
        {
            if (shared != null)
            {
                Catalog loaded = shared.Read();
                if (loaded == null) throw new InvalidDataException("بانک مشترک خالی است. در تنظیمات محل ذخیره، راه‌اندازی اولیه را انجام بده.");
                return loaded;
            }
            Directory.CreateDirectory(DirectoryPath);
            if (!File.Exists(FilePath))
            {
                Catalog seed = ReadFile(seedPath);
                Save(seed);
                return seed;
            }
            return ReadFile(FilePath);
        }
        public static Catalog ReadFile(string path)
        {
            FileInfo info = new FileInfo(path);
            if (info.Length > 10 * 1024 * 1024) throw new InvalidDataException("فایل موضوع‌ها بیش از ۱۰ مگابایت است.");
            Catalog catalog = Json.Read<Catalog>(File.ReadAllText(path, Encoding.UTF8));
            Validate(catalog);
            return catalog;
        }
        public static void Validate(Catalog catalog)
        {
            if (catalog == null || catalog.version != 1 || catalog.topics == null)
                throw new InvalidDataException("ساختار یا نسخهٔ فایل موضوع‌ها معتبر نیست.");
            if (double.IsNaN(catalog.threshold) || catalog.threshold < .50 || catalog.threshold > .99)
                throw new InvalidDataException("آستانه باید بین ۰٫۵۰ و ۰٫۹۹ باشد.");
            if (catalog.topics.Count > 500) throw new InvalidDataException("حداکثر ۵۰۰ موضوع مجاز است.");
            HashSet<string> ids = new HashSet<string>();
            foreach (Topic topic in catalog.topics)
            {
                if (topic == null || String.IsNullOrWhiteSpace(topic.id) || !ids.Add(topic.id))
                    throw new InvalidDataException("شناسهٔ موضوع نامعتبر یا تکراری است.");
                CheckText(topic.name, 120, "عنوان موضوع");
                if (topic.aliases == null || topic.examples == null || topic.warnings == null)
                    throw new InvalidDataException("فهرست‌های موضوع ناقص‌اند.");
                if (topic.aliases.Count > 100 || topic.examples.Count > 100 || topic.warnings.Count > 200)
                    throw new InvalidDataException("هر موضوع حداکثر ۱۰۰ عبارت، ۱۰۰ مثال و ۲۰۰ هشدار دارد.");
                foreach (string alias in topic.aliases) CheckText(alias, 200, "عبارت مرتبط");
                foreach (string example in topic.examples) CheckText(example, 1000, "جملهٔ نمونه");
                foreach (WarningRule warning in topic.warnings)
                {
                    if (warning == null) throw new InvalidDataException("هشدار نامعتبر است.");
                    CheckText(warning.text, 2000, "متن هشدار");
                    if (warning.area == null || warning.area.Length > 200) throw new InvalidDataException("نام بخش نامعتبر است.");
                    if (!new[] { "کم", "متوسط", "زیاد" }.Contains(warning.severity))
                        throw new InvalidDataException("اهمیت هشدار باید کم، متوسط یا زیاد باشد.");
                }
            }
        }
        private static void CheckText(string text, int limit, string label)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > limit)
                throw new InvalidDataException(label + " نباید خالی باشد و حداکثر " + limit + " نویسه دارد.");
        }
        public void Save(Catalog catalog)
        {
            if (shared != null) { shared.Save(catalog); return; }
            Validate(catalog);
            Directory.CreateDirectory(DirectoryPath);
            string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, Json.Write(catalog), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, FilePath + ".bak");
                else File.Move(temporary, FilePath);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
