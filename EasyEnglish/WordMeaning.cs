namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        // === MODELS ===
        public class WordMeaning
        {
            public string PartOfSpeech { get; set; } = "";
            public string Type => TranslatePOS(PartOfSpeech);
            private string TranslatePOS(string pos)
            {
                if (string.IsNullOrEmpty(pos)) return "";
                string lower = pos.ToLower();
                if (lower.Contains("noun")) return "Danh từ (Noun)";
                if (lower.Contains("verb") && !lower.Contains("ad")) return "Động từ (Verb)";
                if (lower.Contains("adj")) return "Tính từ (Adjective)";
                if (lower.Contains("adv")) return "Trạng từ (Adverb)";
                return char.ToUpper(pos[0]) + pos.Substring(1);
            }
        }

    }
}