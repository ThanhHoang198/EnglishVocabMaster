namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        public class AppSettings
        {
            public int ExamTime { get; set; } = 10;
            public int QuestionsCount { get; set; } = 10;
            public bool GameMeaning { get; set; } = true;
            public bool GameMeaningViEn { get; set; } = true;
            public bool GameImage { get; set; } = true;
            public bool GameMissing { get; set; } = true;
            public bool GameListen { get; set; } = true;
            public int VoiceSpeed { get; set; } = 0;
        }
    
    
    }
}