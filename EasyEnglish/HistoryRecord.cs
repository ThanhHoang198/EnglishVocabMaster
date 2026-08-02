using EasyEnglish;
using static System.Net.Mime.MediaTypeNames;

namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        public class HistoryRecord : IHistoryRecord
        {
            public DateTime Date { get; set; }
            public TimeSpan TotalTime { get; set; }
            public string Type { get; set; } = string.Empty;
            public string TopicName { get; set; } = string.Empty;
            public string ScoreText { get; set; } = string.Empty;
            public int TotalWord { get; set; }
            public int LearnedWord { get; set; }
            public Dictionary<string,List<GameType>> WrongWordsDic { get; set; } = new Dictionary<string, List<GameType>>();
            public string WrongWordsStr { get; set; } = string.Empty;
            public string DisplayText => UpdateDisplayText();
            private string UpdateDisplayText()
            {
                var text=string.Empty;
                text += $"[{Date:dd/MM/yyyy HH:mm}] {Type} '{TopicName}'";
                if (LearnedWord != 0)
                {
                    text += $"- Số từ {LearnedWord}/{TotalWord}";
                }
                if(TotalTime != TimeSpan.Zero)
                {
                    text += $"- Tổng thời gian: {TotalTime.ToString(@"mm\:ss")}";
                }
                if (!string.IsNullOrEmpty(ScoreText))
                {
                    text += $"- Kết quả: {ScoreText}";
                }
                if (WrongWordsDic.Count!=0)
                {
                    text += $"\n   ➜ Cần ôn lại:";
                }
                foreach (var word in SummaryWrongWords(WrongWordsDic))
                {
                    text += $"\n  {word}";
                }
                return text;
            }
            public static List<string> SummaryWrongWords(Dictionary<string,List<GameType>> wrongWordsDic)
            {
                var wrongWords = new List<string>();
                foreach (var kvp in wrongWordsDic)
                {
                    wrongWords.Add( $"{ kvp.Key}: {string.Join(", ", kvp.Value)}");
                }
                return wrongWords;
            }
        }
        
        public class UserConfigHistoryRecord : IHistoryRecord
        {
            public DateTime Date { get; set; }
            public AppSettings Settings { get; set; }
            public string DisplayText => $"[{Date:dd/MM/yyyy HH:mm}] Lưu cấu hình: Time={Settings.ExamTime}, Count={Settings.QuestionsCount}, Speed={Settings.VoiceSpeed}, Game(M={Settings.GameMeaning}, VE={Settings.GameMeaningViEn}, Img={Settings.GameImage}, Miss={Settings.GameMissing}, Listen={Settings.GameListen})";
        }

        public interface IHistoryRecord
        {
            DateTime Date { get; set; }
            string DisplayText { get; }
        }
    }
}