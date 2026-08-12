using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Policy;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using static EnglishVocabApp.MainWindow;
using static System.Net.WebRequestMethods;

namespace EnglishVocabApp
{
    /// <summary>
    /// Interaction logic for AddNewWord.xaml
    /// </summary>
    public partial class AddNewWord : Window
    {
        private string imagePathToSave = ""; // Lưu đường dẫn ảnh (URL mạng hoặc File local)

        public Word CurrentWord { get; }
        public List<string> PartOfSpeechs { get; } = new List<string>
        {
            "Danh từ (Noun)", "Động từ (Verb)", "Tính từ (Adjective)", "Trạng từ (Adverb)", "Cụm từ (Phrase)", "Khác"
        };
        public AddNewWord(Word currentWord)
        {
            InitializeComponent();

            // Nếu người dùng vừa tra thất bại từ "apple", tự động điền "apple" vào ô nhập
            txtEnglish.Text = currentWord.English;
            txtMeaning.Text = currentWord.MainMeaningVi;
            // Load danh sách Từ loại vào ComboBox
            cmbPartOfSpeech.ItemsSource = PartOfSpeechs;
            if (currentWord.Meanings.Count > 0)
            {
                cmbPartOfSpeech.SelectedItem = PartOfSpeechs.FirstOrDefault(x => x == currentWord.Meanings[0].Type);
            }
            else
            {
                cmbPartOfSpeech.SelectedIndex = 0;
            }
            if (currentWord.ImageUrl != string.Empty)
            {
                LoadImage(currentWord.ImageUrl);
                txtImageUrl.Text = currentWord.ImageUrl;
                imagePathToSave = currentWord.ImageUrl;
            }
            CurrentWord = currentWord;
        }

        // 1. TẢI ẢNH TỪ LINK TRÊN MẠNG (Đề xuất web)
        private void LoadWebImage_Click(object sender, RoutedEventArgs e)
        {
            if (!txtImageUrl.Text.Contains("https"))
            {
                return;
            }
            var template = $"https://tse1.mm.bing.net/th?q={txtEnglish.Text.ToLower().Trim()}+clipart";
            if (txtImageUrl.Text.Contains("https") && txtImageUrl.Text != template)
            {
                LoadImage(txtImageUrl.Text);
            }
            else
            {
                txtImageUrl.Text = template;
            }    
            try
            {
                LoadImage(txtImageUrl.Text);
                imagePathToSave = txtImageUrl.Text; // Nhớ lại link này để lát lưu vào DB
            }
            catch
            {
                MessageBox.Show("Không thể tải ảnh từ Link này. Hãy thử link khác!", "Lỗi ảnh", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadImage(string url)
        {
            BitmapImage bitmap = new BitmapImage(new Uri(url, UriKind.Absolute));
            imgPreview.Source = bitmap;
        }

        // 2. CHỌN ẢNH TỪ MÁY TÍNH (Dự phòng)
        private void BrowseLocalImage_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Filter = "Image files (*.png;*.jpeg;*.jpg)|*.png;*.jpeg;*.jpg"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                string localPath = openFileDialog.FileName;
                txtImageUrl.Text = localPath; // Điền đường dẫn vào ô text

                // Hiển thị lên màn hình
                LoadImage(localPath);
                imagePathToSave = localPath;
            }
        }

        // 3. LƯU TỪ VÀO DATABASE
        private void SaveWord_Click(object sender, RoutedEventArgs e)
        {
            // Kiểm tra validate cơ bản
            if (string.IsNullOrWhiteSpace(txtEnglish.Text) || string.IsNullOrWhiteSpace(txtMeaning.Text))
            {
                MessageBox.Show("Vui lòng nhập đủ Từ tiếng Anh và Nghĩa tiếng Việt!", "Cảnh báo");
                return;
            }

            CurrentWord.English = txtEnglish.Text.ToLower().Trim();
            CurrentWord.MainMeaningVi = txtMeaning.Text.ToLower().Trim();
            CurrentWord.ImageUrl = imagePathToSave; // Lưu đường dẫn ảnh (có thể là link web hoặc link máy)
            CurrentWord.Meanings.Clear();
            CurrentWord.Meanings.Add(new WordMeaning { PartOfSpeech = cmbPartOfSpeech.SelectedItem.ToString() });
            // Trả về kết quả thành công và đóng form
            this.DialogResult = true;
            this.Close();
        }
    }
}
