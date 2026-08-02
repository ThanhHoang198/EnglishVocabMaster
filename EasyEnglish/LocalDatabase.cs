using System.IO;
using System.Text.Json;

namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        public class LocalDatabase
        {
            public List<Topic> Topics { get; set; } = new List<Topic>();
            public List<HistoryRecord> History { get; set; } = new List<HistoryRecord>();
            public List<UserConfigHistoryRecord> ConfigHistory { get; set; } = new List<UserConfigHistoryRecord>();
            public AppSettings Settings { get; set; } = new AppSettings();

            public static LocalDatabase LoadFromFile(string filePath)
            {
                var db=JsonSerializer.Deserialize<LocalDatabase>(File.ReadAllText(filePath));
                foreach(var topic in db.Topics)
                {
                    var learnLog = db.History.Where(h => h.TopicName == topic.Name && h.Type != null && h.Type == "Luyện Tập").ToList();

                    if (topic.LearnCount==0)
                    {
                        topic.LearnCount = learnLog.Count;
                    }
                    if (topic.LastLearnDate == default(DateTime) && learnLog.Count > 0)
                    {
                        topic.LastLearnDate = learnLog.Max(h => h.Date);
                    }
                    var testLog = db.History.Where(h => h.TopicName == topic.Name && h.Type != null && h.Type.Contains("Kiểm Tra")).ToList();

                    if (topic.TestCount == 0)
                    {
                        topic.TestCount = testLog.Count;
                    }
                    if (topic.LastTestDate == default(DateTime) && testLog.Count > 0)
                    {
                        topic.LastTestDate = testLog.Max(h => h.Date);
                    }
                }
                return db;
            }
        }
    
    
    }
}