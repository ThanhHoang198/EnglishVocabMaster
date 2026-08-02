
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        public class Topic:INotifyPropertyChanged
        {
            private int learnCount = 0;
            private int testCount = 0;

            public string Name { get; set; }
            public List<Word> Words { get; set; } = new List<Word>();
            public int TotalWords => Words != null ? Words.Count : 0;
            public int LearnCount 
            {
                get => learnCount;
                set
                {
                    learnCount = value;
                    OnPropertyChanged();
                }
            }
            public int TestCount 
            { 
                get => testCount;
                set
                {
                    testCount = value;
                    OnPropertyChanged();
                }
            }
            public DateTime LastTestDate { get; set; }
            public DateTime LastLearnDate { get; set; }

            // THÊM ĐOẠN NÀY XUỐNG CUỐI CLASS:
            public event PropertyChangedEventHandler PropertyChanged;
            protected void OnPropertyChanged([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}