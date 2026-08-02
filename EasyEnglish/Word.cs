using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EnglishVocabApp
{
    public partial class MainWindow
    {
        public class Word:INotifyPropertyChanged
        {
            private int _reviewCount;
            public string English { get; set; }
            public string Phonetic { get; set; } = "/.../";
            public string MainMeaningVi { get; set; } = "";
            public string ImageUrl { get; set; }
            public List<WordMeaning> Meanings { get; set; } = new List<WordMeaning>();
            public string EnglishUpper => English?.ToUpper();
            public bool IsSelectedForLesson { get; set; } = false;
            public int ReviewCount
            {
                get { return _reviewCount; }
                set
                {
                    if (_reviewCount != value)
                    {
                        _reviewCount = value;
                        OnPropertyChanged(); // Phát tín hiệu báo giao diện cập nhật!
                    }
                }
            }

            // THÊM ĐOẠN NÀY XUỐNG CUỐI CLASS:
            public event PropertyChangedEventHandler PropertyChanged;
            protected void OnPropertyChanged([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }
    
    
    }
}