using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Speech.Synthesis;
using System.Windows.Threading;
using System.Diagnostics;
using EasyEnglish;

namespace EnglishVocabApp
{
    public partial class MainWindow : Window
    {

        private string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppDatabase.json");
        private LocalDatabase db = new LocalDatabase();
        private Word currentWordSearched;
        private HttpClient httpClient = new HttpClient();

        private SpeechSynthesizer synthMale = new SpeechSynthesizer();
        private SpeechSynthesizer synthFemale = new SpeechSynthesizer();

        // --- Biến Luyện Tập ---
        private Topic currentLearningTopic;
        private List<Word> currentLessonWords = new List<Word>();
        private int currentQuestionIndex = 0;
        private int totalQuestionsForSession = 10;
        private List<Word> questionPool = new List<Word>(); // Danh sách đã xáo trộn
        private Queue<GameType> gameQueue = new Queue<GameType>();
        private Queue<GameType> examGameQueue = new Queue<GameType>();
        private string currentCorrectAnswer = "";
        private GameType activeGameType;

        // --- Biến Kiểm Tra (Exam) ---
        private DispatcherTimer examTimer = new DispatcherTimer();
        private DispatcherTimer examAudioTimer = new DispatcherTimer();
        private int examTimeLeft = 10;
        private int examScore = 0;
        private Word currentExamWord; // Truy ngược từ gốc
        private Word currentLearnWord; // Truy ngược từ gốc
        private Dictionary<string, List<GameType>> examWrongWords = new Dictionary<string, List<GameType>>();
        private Stopwatch lessonStopwatch = new Stopwatch();
        public MainWindow()
        {
            InitializeComponent();
            LoadLocalDatabase();
            InitializeDefaultUI();
            InitializeSpeech();

            examTimer.Interval = TimeSpan.FromSeconds(1);
            examTimer.Tick += ExamTimer_Tick;
            examAudioTimer.Interval = TimeSpan.FromSeconds(2);
            examAudioTimer.Tick += ExamAudioTimer_Tick;
        }

        private void InitializeSpeech()
        {
            try
            {
                synthMale.SelectVoiceByHints(VoiceGender.Male, VoiceAge.Adult, 0, new System.Globalization.CultureInfo("en-US"));
                synthFemale.SelectVoiceByHints(VoiceGender.Female, VoiceAge.Adult, 0, new System.Globalization.CultureInfo("en-US"));
                // THÊM 2 DÒNG NÀY ĐỂ ÁP DỤNG TỐC ĐỘ:
                synthMale.Rate = db.Settings.VoiceSpeed;
                synthFemale.Rate = db.Settings.VoiceSpeed;
            }
            catch { }
        }

        private void LoadLocalDatabase()
        {
            try
            {
                if (File.Exists(dbPath))
                {
                    db = LocalDatabase.LoadFromFile(dbPath);
                }
                else
                {
                    db = new LocalDatabase();
                    db.Topics.Add(new Topic { Name = "Từ Vựng Cơ Bản" });
                    SaveLocalDatabase();
                }
            }
            catch
            {
                db = new LocalDatabase();
            }
        }

        private void SaveLocalDatabase()
        {
            try
            {
                File.WriteAllText(dbPath, JsonSerializer.Serialize(db, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            { }
        }
        private List<IHistoryRecord> GetAllHistoryRecords()
        {
            var allRecords = new List<IHistoryRecord>();
            allRecords.AddRange(db.History);
            allRecords.AddRange(db.ConfigHistory);
            return allRecords.OrderByDescending(r => r.Date).ToList();
        }
        private void InitializeDefaultUI()
        {
            RefreshTopicDropdowns();

            sldExamTime.Value = db.Settings.ExamTime;
            txtExamSetupInfo.Text = $"Vào Tab 'Nhóm Từ Vựng' và chọn ⏱ Thi nhé ({db.Settings.ExamTime}s/câu)";

            sldQuestionsCount.Value = db.Settings.QuestionsCount;
            chkMatchMeaning.IsChecked = db.Settings.GameMeaning;
            chkMatchMeaningViEn.IsChecked = db.Settings.GameMeaningViEn;
            chkMatchImage.IsChecked = db.Settings.GameImage;
            chkMissingLetters.IsChecked = db.Settings.GameMissing;
            chkListenSelect.IsChecked = db.Settings.GameListen;
            sldVoiceSpeed.Value = db.Settings.VoiceSpeed;
            lstHistory.ItemsSource = GetAllHistoryRecords();
        }

        private void RefreshTopicDropdowns()
        {
            cboTopicSelect.ItemsSource = null; cboTopicSelect.ItemsSource = db.Topics.Select(t => t.Name).ToList();
            if (db.Topics.Count > 0) cboTopicSelect.SelectedIndex = 0;
            lstTopics.ItemsSource = null; lstTopics.ItemsSource = db.Topics;
        }



        // ================= TRA TỪ (CHỈ LẤY LOẠI TỪ) =================
        private async void Search_Click(object sender, RoutedEventArgs e)
        {
            string keyword = txtSearch.Text.ToLower().Trim();

            if (!System.Text.RegularExpressions.Regex.IsMatch(keyword, @"^[a-zA-Z\s\-']+$"))
            {
                MessageBox.Show("Vui lòng chỉ nhập tiếng Anh hợp lệ (không dấu tiếng Việt, không chứa số).", "Lỗi nhập liệu");
                return;
            }

            WelcomePanel.Visibility = Visibility.Collapsed;
            ResultGrid.Visibility = Visibility.Collapsed;
            txtLoading.Visibility = Visibility.Visible;
            txtSaveStatus.Text = "";

            try
            {
                currentWordSearched = new Word { English = keyword };

                string translation = await TranslateText(keyword);
                if (string.IsNullOrEmpty(translation) || translation.ToLower() == keyword.ToLower())
                {
                    txtLoading.Visibility = Visibility.Collapsed; WelcomePanel.Visibility = Visibility.Visible;
                    MessageBox.Show("Từ vựng không tồn tại trong từ điển hoặc dịch lỗi.", "Lỗi"); return;
                }
                currentWordSearched.MainMeaningVi = translation;

                string dictUrl = $"https://api.dictionaryapi.dev/api/v2/entries/en/{keyword}";
                HttpResponseMessage response = await httpClient.GetAsync(dictUrl);

                if (!response.IsSuccessStatusCode)
                {
                    txtLoading.Visibility = Visibility.Collapsed; WelcomePanel.Visibility = Visibility.Visible;
                    //MessageBox.Show("Từ vựng không tồn tại trong từ điển gốc. Vui lòng nhập từ khác hợp lệ!", "Lỗi tra từ"); return;

                    // NẾU TÌM KHÔNG THẤY
                    var result = MessageBox.Show($"Không tìm thấy từ '{keyword}'. Bạn có muốn tự thêm từ này không?",
                                                 "Chưa có dữ liệu",
                                                 MessageBoxButton.YesNo,
                                                 MessageBoxImage.Question);

                    if (result == MessageBoxResult.Yes)
                    {
                        // Mở Cửa sổ thêm từ, truyền cái từ đang tra dở vào để nó tự điền sẵn
                        AddNewWord addForm = new AddNewWord(currentWordSearched);

                        // ShowDialog() sẽ chặn màn hình chính lại đợi đến khi form kia đóng
                        if (addForm.ShowDialog() == true)
                        {
                            SaveWord_Click(null, null); // Gọi lại hàm lưu từ vào DB
                            MessageBox.Show("Đã thêm từ thành công!");
                        }
                    }
                    return;
                }

                string dictResponse = await response.Content.ReadAsStringAsync();
                using (JsonDocument doc = JsonDocument.Parse(dictResponse))
                {
                    var firstEntry = doc.RootElement[0];
                    if (firstEntry.TryGetProperty("phonetic", out JsonElement phoneticProp))
                        currentWordSearched.Phonetic = phoneticProp.GetString();

                    if (firstEntry.TryGetProperty("meanings", out JsonElement meaningsProp))
                    {
                        int count = 0;
                        foreach (var m in meaningsProp.EnumerateArray())
                        {
                            if (count >= 2) break;
                            string pos = m.GetProperty("partOfSpeech").GetString();
                            currentWordSearched.Meanings.Add(new WordMeaning { PartOfSpeech = pos });
                            count++;
                        }
                    }
                }

                currentWordSearched.ImageUrl = $"https://tse1.mm.bing.net/th?q={keyword}+clipart";

                txtEngWord.Text = currentWordSearched.EnglishUpper;
                txtPhonetic.Text = currentWordSearched.Phonetic;
                txtMainMeaningVi.Text = char.ToUpper(currentWordSearched.MainMeaningVi[0]) + currentWordSearched.MainMeaningVi.Substring(1);

                if (currentWordSearched.Meanings.Count > 0)
                {
                    txtType1.Text = $"Từ loại 1: {currentWordSearched.Meanings[0].Type}";
                }
                else { txtType1.Text = ""; }

                if (currentWordSearched.Meanings.Count > 1)
                {
                    panelType2.Visibility = Visibility.Visible;
                    txtType2.Text = $"Từ loại 2: {currentWordSearched.Meanings[1].Type}";
                }
                else { panelType2.Visibility = Visibility.Collapsed; }

                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(currentWordSearched.ImageUrl, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                imgWord.Source = bitmap;

                txtLoading.Visibility = Visibility.Collapsed; ResultGrid.Visibility = Visibility.Visible;
                CheckWordInTopic();
            }
            catch (Exception ex)
            {
                txtLoading.Visibility = Visibility.Collapsed; WelcomePanel.Visibility = Visibility.Visible;
                MessageBox.Show("Lỗi kết nối. Vui lòng kiểm tra mạng.", "Lỗi");
            }
        }
        private void txtSearch_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            // Kiểm tra nếu phím được nhấn là phím Enter
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                // Gọi lại hàm tra từ giống hệt như khi bấm nút
                Search_Click(sender, e);
            }
        }
        private async Task<string> TranslateText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            try
            {
                string url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=vi&dt=t&q={Uri.EscapeDataString(text)}";
                string result = await httpClient.GetStringAsync(url);
                using (JsonDocument doc = JsonDocument.Parse(result)) { return doc.RootElement[0][0][0].GetString(); }
            }
            catch { return text; }
        }

        private void CheckWordInTopic()
        {
            if (currentWordSearched == null) return;
            // Kiểm tra xem từ vừa tra có nằm trong danh sách từ của Topic hiện tại không
            var topic = db.Topics.FirstOrDefault(t => t.Name == cboTopicSelect.SelectedItem?.ToString());
            if (topic != null)
            {
                if (!topic.Words.Any(w => w.English == currentWordSearched.English))
                {
                    txtExistStatus.Text = "Từ này chưa có trong nhóm.";
                    txtExistStatus.Foreground = Brushes.Green;
                    btnSaveWord.Visibility = Visibility.Visible; // Mở nút Add
                }
                else
                {
                    txtExistStatus.Text = "Từ này đã có trong nhóm!";
                    txtExistStatus.Foreground = Brushes.Orange;
                    btnSaveWord.Visibility = Visibility.Hidden; // Khóa nút Add
                }
            }
        }

        private void cboTopicSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CheckWordInTopic();
        }

        // ================= ÂM THANH =================
        private void PlayAudioFemale_Click(object sender, RoutedEventArgs e) { try { synthFemale.SpeakAsyncCancelAll(); synthFemale.SpeakAsync(txtEngWord.Text); } catch { } }
        private void PlayAudioMale_Click(object sender, RoutedEventArgs e) { try { synthMale.SpeakAsyncCancelAll(); synthMale.SpeakAsync(txtEngWord.Text); } catch { } }
        private void PlayQuickAudioFemale_Click(object sender, RoutedEventArgs e) { if (lstWordsInTopic.SelectedItem is Word w) { synthFemale.SpeakAsyncCancelAll(); synthFemale.SpeakAsync(w.English); } }
        private void PlayQuickAudioMale_Click(object sender, RoutedEventArgs e) { if (lstWordsInTopic.SelectedItem is Word w) { synthMale.SpeakAsyncCancelAll(); synthMale.SpeakAsync(w.English); } }
        private void PlayQuestionAudioFemale_Click(object sender, RoutedEventArgs e) { try { synthFemale.SpeakAsyncCancelAll(); synthFemale.SpeakAsync(currentLearnWord.English); } catch { } }
        private void PlayQuestionAudioMale_Click(object sender, RoutedEventArgs e) { try { synthMale.SpeakAsyncCancelAll(); synthMale.SpeakAsync(currentLearnWord.English); } catch { } }

        private void ReadEnglishTextRandomVoice(string text)
        {
            try
            {
                if (new Random().Next(2) == 0) { synthFemale.SpeakAsyncCancelAll(); synthFemale.SpeakAsync(text); }
                else { synthMale.SpeakAsyncCancelAll(); synthMale.SpeakAsync(text); }
            }
            catch { }
        }

        // ================= QUẢN LÝ NHÓM =================
        private void SaveWord_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (currentWordSearched == null) return;
                var topic = db.Topics.FirstOrDefault(t => t.Name == cboTopicSelect.SelectedItem?.ToString());
                if (topic != null)
                {
                    if (!topic.Words.Any(w => w.English == currentWordSearched.English))
                    {
                        topic.Words.Add(currentWordSearched); SaveLocalDatabase();
                        txtSaveStatus.Text = "✓ Đã lưu từ thành công!";
                        if (lstTopics.SelectedItem == topic) LstTopics_SelectionChanged(null, null);
                        lstTopics.Items.Refresh();
                    }
                    else txtSaveStatus.Text = "Từ này đã tồn tại trong nhóm!";
                }
            }
            catch { }
        }

        private void AddTopic_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = Microsoft.VisualBasic.Interaction.InputBox("Nhập tên nhóm mới:", "Thêm Nhóm");
                if (!string.IsNullOrWhiteSpace(name) && !db.Topics.Any(t => t.Name.ToLower() == name.ToLower()))
                {
                    db.Topics.Add(new Topic { Name = name }); SaveLocalDatabase(); RefreshTopicDropdowns();
                }
            }
            catch { }
        }

        private void EditTopic_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (lstTopics.SelectedItem is Topic t)
                {
                    string newName = Microsoft.VisualBasic.Interaction.InputBox("Sửa tên nhóm:", "Sửa Nhóm", t.Name);
                    if (!string.IsNullOrWhiteSpace(newName) && !db.Topics.Any(x => x.Name.ToLower() == newName.ToLower() && x != t))
                    {
                        ChangeLogToNewName(t.Name, newName);
                        t.Name = newName;
                        SaveLocalDatabase();
                        RefreshTopicDropdowns();
                        lstHistory.ItemsSource = GetAllHistoryRecords();
                    }
                }
                else MessageBox.Show("Vui lòng chọn 1 nhóm bên dưới để sửa.");
            }
            catch { }
        }
        private void ChangeLogToNewName(string oldName, string newName)
        {
            foreach (var record in db.History)
            {
                if (record.TopicName == oldName)
                {
                    record.TopicName = newName;
                }
            }
        }
        private void DeleteTopic_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (lstTopics.SelectedItem is Topic t)
                {
                    if (MessageBox.Show($"Xóa nhóm '{t.Name}'?", "Xác nhận", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    {
                        db.Topics.Remove(t); SaveLocalDatabase(); RefreshTopicDropdowns();
                        lstWordsInTopic.ItemsSource = null; QuickViewPanel.Visibility = Visibility.Collapsed;
                    }
                }
                else MessageBox.Show("Vui lòng chọn 1 nhóm để xóa.");
            }
            catch { }
        }

        private void LstTopics_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (lstTopics.SelectedItem is Topic t) { lstWordsInTopic.ItemsSource = null; lstWordsInTopic.ItemsSource = t.Words; QuickViewPanel.Visibility = Visibility.Collapsed; }
        }

        private void LstWordsInTopic_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (lstWordsInTopic.SelectedItem is Word w)
                {
                    txtQuickEng.Text = w.EnglishUpper;
                    txtQuickPhonetic.Text = w.Phonetic;
                    txtQuickVi.Text = char.ToUpper(w.MainMeaningVi[0]) + w.MainMeaningVi.Substring(1);

                    if (w.Meanings != null && w.Meanings.Count > 0)
                    {
                        txtQuickType1.Text = $"Từ loại 1: {w.Meanings[0].Type}";
                    }
                    if (w.Meanings != null && w.Meanings.Count > 1)
                    {
                        panelQuickType2.Visibility = Visibility.Visible;
                        txtQuickType2.Text = $"Từ loại 2: {w.Meanings[1].Type}";
                    }
                    else { panelQuickType2.Visibility = Visibility.Collapsed; }

                    // Kiểm tra xem URL có trống hoặc null không
                    if (string.IsNullOrWhiteSpace(w.ImageUrl))
                    {
                        // Clear ảnh (Xóa ảnh cũ trên màn hình)
                        imgQuickView.Source = null;
                    }
                    else
                    {
                        try
                        {
                            BitmapImage bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.UriSource = new Uri(w.ImageUrl, UriKind.Absolute);
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.EndInit();

                            // Hiển thị ảnh mới
                            imgQuickView.Source = bmp;
                        }
                        catch
                        {
                            // Bắt lỗi dự phòng: Nếu URL có chữ nhưng bị sai định dạng (link hỏng)
                            // Thì cũng clear ảnh luôn để không bị văng app
                            imgQuickView.Source = null;
                        }
                    }

                    QuickViewPanel.Visibility = Visibility.Visible;
                }
            }
            catch { }
        }

        private void EditWordMeaning_Click(object sender, RoutedEventArgs e)
        {
            if (lstWordsInTopic.SelectedItem is Word w)
            {
                // Nhập nghĩa mới qua hộp thoại
                AddNewWord addForm = new AddNewWord(w);

                // ShowDialog() sẽ chặn màn hình chính lại đợi đến khi form kia đóng
                //    string newMeaning = Microsoft.VisualBasic.Interaction.InputBox(
                //    $"Nhập nghĩa tiếng Việt mới cho từ '{w.English}':",
                //    "Sửa Nghĩa Từ Vựng",
                //    w.MainMeaningVi);

                //if (!string.IsNullOrWhiteSpace(newMeaning))
                //{
                //    w.MainMeaningVi = newMeaning;
                if (addForm.ShowDialog() == true)
                {
                    SaveLocalDatabase();
                    // Cập nhật lại giao diện hiển thị ngay lập tức
                    LstWordsInTopic_SelectionChanged(null, null);
                    MessageBox.Show("Đã cập nhật nghĩa thành công!");
                }
            }
            else
            {
                MessageBox.Show("Vui lòng chọn một từ vựng bên trên để sửa.");
            }
        }
        private void DeleteWord_Click(object sender, RoutedEventArgs e)
        {
            if (lstTopics.SelectedItem is Topic t && lstWordsInTopic.SelectedItem is Word w)
            {
                if (MessageBox.Show($"Xóa từ '{w.EnglishUpper}'?", "Xác nhận", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    t.Words.Remove(w); SaveLocalDatabase();
                    lstWordsInTopic.ItemsSource = null; lstWordsInTopic.ItemsSource = t.Words;
                    QuickViewPanel.Visibility = Visibility.Collapsed;
                    lstTopics.Items.Refresh();
                }
            }
            else MessageBox.Show("Vui lòng chọn một từ vựng bên trên để xóa.");
        }

        private void MoveMultipleWords_Click(object sender, RoutedEventArgs e)
        {
            var currentLearningTopic = lstTopics.SelectedItem as Topic;
            if (currentLearningTopic == null) { MessageBox.Show("Vui lòng chọn 1 nhóm bên tay trái để bắt đầu!"); return; }


            // Lưu ý: Đổi "IsSelected" thành đúng tên thuộc tính CheckBox của bạn
            var wordsToMove = currentLearningTopic.Words.Where(w => w.IsSelectedForLesson).ToList();

            // Nếu không có từ nào được chọn thì báo lỗi
            if (wordsToMove.Count == 0)
            {
                MessageBox.Show("Vui lòng tích chọn ít nhất 1 từ để chuyển!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 2. TẠO CỬA SỔ POP-UP ĐỂ CHỌN NHÓM ĐÍCH
            Window moveWindow = new Window
            {
                Title = $"Chuyển {wordsToMove.Count} từ sang nhóm mới",
                Width = 350,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize
            };

            StackPanel panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock { Text = $"Bạn đang chọn {wordsToMove.Count} từ. Chọn nhóm đích:", Margin = new Thickness(0, 0, 0, 10) });

            ComboBox cmbGroups = new ComboBox
            {
                // Tải danh sách nhóm (Nên loại bỏ nhóm đang xem hiện tại để tránh chuyển nhầm về chỗ cũ)
                ItemsSource = db.Topics.Where(x => x.Name != currentLearningTopic.Name).ToList(),
                DisplayMemberPath = "Name",
                SelectedIndex = 0
            };
            panel.Children.Add(cmbGroups);

            Button btnConfirm = new Button
            {
                Content = "Xác nhận chuyển",
                Margin = new Thickness(0, 20, 0, 0),
                Padding = new Thickness(10)
            };

            // 3. LOGIC KHI BẤM NÚT XÁC NHẬN CHUYỂN
            btnConfirm.Click += (s, args) =>
            {
                if (cmbGroups.SelectedItem != null)
                {
                    Topic targetGroup = (Topic)cmbGroups.SelectedItem;

                    // --- VÒNG LẶP XỬ LÝ HÀNG LOẠT ---
                    foreach (var word in wordsToMove)
                    {
                        targetGroup.Words.Add(word);

                        // Bỏ dấu tích (Reset lại trạng thái cho sạch sẽ)
                        word.IsSelectedForLesson = false;

                        // Xóa từ này khỏi danh sách đang hiển thị trên màn hình
                        currentLearningTopic.Words.Remove(word);
                    }

                    // [RẤT QUAN TRỌNG]: Lưu Database 1 lần duy nhất ở bên NGOÀI vòng lặp
                    SaveLocalDatabase();

                    MessageBox.Show($"Đã chuyển thành công {wordsToMove.Count} từ!");
                    moveWindow.Close();

                    // Nếu bạn có hiển thị tổng số từ của nhóm trên màn hình này, hãy gọi hàm Refresh để nó cập nhật lại số lượng nhé.
                    lstWordsInTopic.Items.Refresh();
                    lstTopics.Items.Refresh();
                }
            };

            panel.Children.Add(btnConfirm);
            moveWindow.Content = panel;
            moveWindow.ShowDialog();
        }

        private void SaveSettings_Click(object sender, RoutedEventArgs e)
        {
            db.Settings.ExamTime = (int)sldExamTime.Value;
            db.Settings.QuestionsCount = (int)sldQuestionsCount.Value;
            db.Settings.GameMeaning = chkMatchMeaning.IsChecked ?? true;
            db.Settings.GameMeaningViEn = chkMatchMeaningViEn.IsChecked ?? true;
            db.Settings.GameImage = chkMatchImage.IsChecked ?? true;
            db.Settings.GameMissing = chkMissingLetters.IsChecked ?? true;
            db.Settings.GameListen = chkListenSelect.IsChecked ?? true;

            txtExamSetupInfo.Text = $"Hãy qua Tab 'Nhóm Từ Vựng' và chọn ⏱ Thi nhé ({db.Settings.ExamTime}s/câu)";
            db.Settings.VoiceSpeed = (int)sldVoiceSpeed.Value;

            // CẬP NHẬT TRỰC TIẾP LÊN GIỌNG ĐỌC MÀ KHÔNG CẦN KHỞI ĐỘNG LẠI:
            synthMale.Rate = db.Settings.VoiceSpeed;
            synthFemale.Rate = db.Settings.VoiceSpeed;
            db.ConfigHistory.Add(new UserConfigHistoryRecord
            {
                Date = DateTime.Now,
                Settings = db.Settings
            });
            SaveLocalDatabase();
            lstHistory.ItemsSource = GetAllHistoryRecords();
            MessageBox.Show("Đã lưu Cấu Hình thành công!", "Thành công");
        }

        // ================= CÁC NÚT VÀO HỌC (TAB QUẢN LÝ) =================
        private void StartTopicLesson_Click(object sender, RoutedEventArgs e) { SetupLessonOrExam(false, false); }
        private void StartSelectedLesson_Click(object sender, RoutedEventArgs e) { SetupLessonOrExam(true, false); }
        private void StartTopicExam_Click(object sender, RoutedEventArgs e)
        {
            SetupLessonOrExam(false, true);
            foreach (TabItem tab in MainTabControl.Items)
            {
                if (tab != ExamTab) // ExamTab là tên (x:Name) của cái tab chứa bài thi
                {
                    tab.IsEnabled = false;
                }
            }
        }
        private void StartSelectedExam_Click(object sender, RoutedEventArgs e)
        {
            SetupLessonOrExam(true, true);
            foreach (TabItem tab in MainTabControl.Items)
            {
                if (tab != ExamTab) // ExamTab là tên (x:Name) của cái tab chứa bài thi
                {
                    tab.IsEnabled = false;
                }
            }
        }

        private void SetupLessonOrExam(bool isSelectedOnly, bool isExam)
        {
            try
            {
                currentLearningTopic = lstTopics.SelectedItem as Topic;
                if (currentLearningTopic == null) { MessageBox.Show("Vui lòng chọn 1 nhóm bên tay trái để bắt đầu!"); return; }

                var wordsToUse = isSelectedOnly ? currentLearningTopic.Words.Where(w => w.IsSelectedForLesson).ToList() : currentLearningTopic.Words;

                if (wordsToUse.Count < 4)
                {
                    MessageBox.Show("Cần tối thiểu 4 từ để có đủ đáp án tạo trắc nghiệm. Hãy thêm hoặc tích chọn thêm từ!", "Lưu ý"); return;
                }
                currentLessonWords = wordsToUse;
                totalQuestionsForSession = db.Settings.QuestionsCount * currentLessonWords.Count;
                if (currentLessonWords.Count < 10)
                {
                    totalQuestionsForSession = 30;
                }
                currentQuestionIndex = 0;

                questionPool.Clear();
                if (gameQueue != null) gameQueue.Clear();
                if (examGameQueue != null) examGameQueue.Clear();

                while (questionPool.Count < totalQuestionsForSession)
                {
                    // Xáo trộn toàn bộ từ trong nhóm
                    var shuffledList = currentLessonWords.OrderBy(x => Guid.NewGuid()).ToList();
                    questionPool.AddRange(shuffledList);
                }
                // Cắt cho đúng số lượng câu hỏi cài đặt
                questionPool = questionPool.Take(totalQuestionsForSession).ToList();
                lessonStopwatch.Restart(); // Bắt đầu đếm

                if (isExam)
                {
                    examScore = 0; examWrongWords.Clear();
                    MainTabControl.SelectedItem = ExamTab;
                    ExamSetupPanel.Visibility = Visibility.Collapsed;
                    ExamResultPanel.Visibility = Visibility.Collapsed;
                    ExamRunningPanel.Visibility = Visibility.Visible;
                    LoadExamQuestion();
                }
                else
                {
                    MainTabControl.SelectedItem = LessonTab;
                    LessonSetupPanel.Visibility = Visibility.Collapsed;
                    LessonPanel.Visibility = Visibility.Visible;
                    LoadQuestion();
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // ================= LUYỆN TẬP TỰ DO =================
        private void RestartLesson_Click(object sender, RoutedEventArgs e)
        {
            lessonStopwatch.Restart(); // Bắt đầu đếm
            currentQuestionIndex = 0; if (gameQueue != null) gameQueue.Clear(); LoadQuestion();
        }
        private void EndLesson_Click(object sender, RoutedEventArgs e)
        {
            lessonStopwatch.Stop(); // Dừng đếm
            LessonSetupPanel.Visibility = Visibility.Visible; LessonPanel.Visibility = Visibility.Collapsed;
        }

        private void LoadQuestion()
        {
            try
            {
                if (currentQuestionIndex >= totalQuestionsForSession)
                {
                    currentLearningTopic.LearnCount++;
                    currentLearningTopic.LastLearnDate = DateTime.Now;
                    lessonStopwatch.Stop(); // Dừng đếm
                    // Lấy ra thời gian đã trôi qua
                    TimeSpan timeSpent = lessonStopwatch.Elapsed;
                    db.History.Add(new HistoryRecord { Date = DateTime.Now, TotalTime = timeSpent, Type = "Luyện Tập", TopicName = currentLearningTopic.Name, TotalWord = currentLearningTopic.TotalWords, LearnedWord = currentLessonWords.Count(), ScoreText = $"{totalQuestionsForSession} câu" });
                    SaveLocalDatabase();
                    lstHistory.ItemsSource = GetAllHistoryRecords();
                    LessonPanel.Visibility = Visibility.Collapsed;
                    LessonSetupPanel.Visibility = Visibility.Visible;
                    MessageBox.Show($"🎉 HOÀN THÀNH XUẤT SẮC {totalQuestionsForSession} CÂU!", "Chúc mừng");
                    return;
                }

                progLesson.Maximum = totalQuestionsForSession; progLesson.Value = currentQuestionIndex;
                txtProgress.Text = $"Câu {currentQuestionIndex + 1} / {totalQuestionsForSession}";
                txtFeedback.Text = ""; btnNextQuestion.Visibility = Visibility.Collapsed;
                txtQuestionText.Visibility = imgQuestionImage.Visibility = GameAudioButtons.Visibility = AnswersGrid.Visibility = MissingLettersPanel.Visibility = txtGameHint.Visibility = Visibility.Collapsed;

                currentLearnWord = questionPool[currentQuestionIndex];

                // ==========================================
                // 1. THUẬT TOÁN SHUFFLE BAG (CHIA BÀI 30/70)
                // ==========================================
                if (gameQueue == null) gameQueue = new Queue<GameType>(); // Đề phòng lỗi null

                if (gameQueue.Count == 0)
                {
                    List<GameType> tempGames = new List<GameType>();
                    List<GameType> others = new List<GameType>();

                    // 1. TÍNH TOÁN SỐ LÁ BÀI CỐ ĐỊNH
                    int missingSlots = 0;
                    int imageSlots = 0;

                    // Nếu có bật game Điền chữ -> Cố định cho nó 3 lá (30%)
                    if (db.Settings.GameMissing)
                    {
                        missingSlots = 3;
                        for (int i = 0; i < missingSlots; i++) tempGames.Add(GameType.MissingLetters);
                    }
                    // Nếu có bật game Image -> Cố định cho nó 2 lá (20%)
                    if (db.Settings.GameImage)
                    {
                        imageSlots = 2;
                        for (int i = 0; i < imageSlots; i++) tempGames.Add(GameType.MatchImage);
                    }

                    // Gom các game phụ
                    if (db.Settings.GameMeaning) others.Add(GameType.MatchMeaningEnVi);
                    if (db.Settings.GameMeaningViEn) others.Add(GameType.MatchMeaningViEn);
                    if (db.Settings.GameListen) others.Add(GameType.ListenSelectEnVi);

                    if (others.Count == 0)
                    {
                        others.Add(GameType.MatchMeaningEnVi);
                        others.Add(GameType.MatchMeaningViEn);
                        others.Add(GameType.MissingLetters);
                    }
                    // Xáo trộn nhóm game phụ để chia slot công bằng (tránh game nào cũng đứng đầu)
                    var shuffledOthers = others.OrderBy(x => Guid.NewGuid()).ToList();

                    // 3. TÍNH TOÁN SỐ LÁ BÀI CÒN LẠI VÀ CHIA ĐỀU
                    // Lấy 10 lá trừ đi số lá cố định đã dùng
                    int remainingSlots = 10 - (missingSlots + imageSlots);
                    for (int i = 0; i < remainingSlots; i++)
                    {
                        tempGames.Add(shuffledOthers[i % shuffledOthers.Count]);
                    }

                    // Xáo trộn toàn bộ bộ bài 10 lá và nạp vào Queue
                    var finalShuffle = tempGames.OrderBy(x => Guid.NewGuid()).ToList();
                    foreach (var g in finalShuffle)
                    {
                        gameQueue.Enqueue(g);
                    }
                }

                // Bốc 1 game ra để hiển thị cho câu này
                activeGameType = gameQueue.Dequeue();

                // 2. CHẶN LỖI ẢNH (FALLBACK)
                // ==========================================
                // Nếu bốc trúng game Hình Ảnh, nhưng từ vựng lại không có ảnh -> Bẻ lái sang đoán nghĩa
                if (activeGameType == GameType.MatchImage && string.IsNullOrEmpty(currentLearnWord.ImageUrl))
                {
                    activeGameType = GameType.MatchMeaningEnVi;
                }

                if (activeGameType == GameType.MatchMeaningEnVi)
                {
                    AnswersGrid.Visibility = txtQuestionText.Visibility = Visibility.Visible;
                    txtGameTitle.Text = "Nghĩa tiếng Việt là gì?"; txtQuestionText.Text = currentLearnWord.EnglishUpper; currentCorrectAnswer = currentLearnWord.MainMeaningVi;
                    var options = new List<string> { currentCorrectAnswer };
                    options.AddRange(currentLessonWords.Where(w => w.English != currentLearnWord.English).Select(w => w.MainMeaningVi).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                    PopulateAnswers(options);
                }
                else if (activeGameType == GameType.MatchMeaningViEn)
                {
                    AnswersGrid.Visibility = txtQuestionText.Visibility = Visibility.Visible;
                    txtGameTitle.Text = "Chọn từ tiếng Anh tương ứng:"; txtQuestionText.Text = char.ToUpper(currentLearnWord.MainMeaningVi[0]) + currentLearnWord.MainMeaningVi.Substring(1); currentCorrectAnswer = currentLearnWord.EnglishUpper;
                    var options = new List<string> { currentCorrectAnswer };
                    options.AddRange(currentLessonWords.Where(w => w.English != currentLearnWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                    PopulateAnswers(options);
                }
                else if (activeGameType == GameType.MatchImage)
                {
                    txtGameTitle.Text = "Hình ảnh này là từ gì?";
                    imgQuestionImage.Visibility = AnswersGrid.Visibility = Visibility.Visible;
                    BitmapImage bmp = new BitmapImage(); bmp.BeginInit(); bmp.UriSource = new Uri(currentLearnWord.ImageUrl, UriKind.Absolute); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.EndInit();
                    imgQuestionImage.Source = bmp;
                    currentCorrectAnswer = currentLearnWord.EnglishUpper;
                    var options = new List<string> { currentCorrectAnswer };
                    options.AddRange(currentLessonWords.Where(w => w.English != currentLearnWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                    PopulateAnswers(options);
                }
                else if (activeGameType == GameType.MissingLetters)
                {
                    txtGameTitle.Text = "Điền chữ cái còn thiếu";
                    txtGameHint.Visibility = Visibility.Visible; txtGameHint.Text = $"(Gợi ý: {char.ToUpper(currentLearnWord.MainMeaningVi[0]) + currentLearnWord.MainMeaningVi.Substring(1)})";
                    txtQuestionText.Visibility = MissingLettersPanel.Visibility = Visibility.Visible;
                    txtMissingAnswer.Text = "";

                    string eng = currentLearnWord.EnglishUpper; char[] chars = eng.ToCharArray();
                    int missCount = (int)Math.Ceiling(eng.Length * 0.6);
                    if (missCount == 0 && eng.Length > 0) missCount = 1; if (missCount >= eng.Length) missCount = eng.Length - 1;

                    List<int> randomIndices = Enumerable.Range(0, eng.Length).OrderBy(x => Guid.NewGuid()).Take(missCount).ToList();
                    foreach (int i in randomIndices) chars[i] = '_';

                    txtQuestionText.Text = string.Join(" ", chars); currentCorrectAnswer = eng;
                }
                //else if (activeGameType == "ListenSelect")
                //{
                //    txtGameTitle.Text = "Nghe và chọn từ chính xác";
                //    GameAudioButtons.Visibility = AnswersGrid.Visibility = Visibility.Visible;
                //    currentCorrectAnswer = currentLearnWord.EnglishUpper;
                //    ReadEnglishTextRandomVoice(currentLearnWord.English);
                //    var options = new List<string> { currentCorrectAnswer };
                //    options.AddRange(currentLessonWords.Where(w => w.English != currentLearnWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                //    PopulateAnswers(options);
                //}
                else if (activeGameType == GameType.ListenSelectEnVi)
                {
                    // 1. Cập nhật tiêu đề game để người học biết cần chọn nghĩa tiếng Việt
                    txtGameTitle.Text = "Nghe và chọn nghĩa tiếng Việt";

                    // 2. Hiển thị các panel giao diện cần thiết (nút âm thanh và lưới đáp án)
                    GameAudioButtons.Visibility = AnswersGrid.Visibility = Visibility.Visible;

                    // 3. ĐÁP ÁN ĐÚNG BÂY GIỜ PHẢI LÀ TIẾNG VIỆT
                    currentCorrectAnswer = currentLearnWord.MainMeaningVi;

                    // 4. LUÔN LUÔN đọc từ bằng tiếng Anh (dùng word.English gốc thay vì currentCorrectAnswer)
                    ReadEnglishTextRandomVoice(currentLearnWord.English);

                    // 5. TẠO DANH SÁCH ĐÁP ÁN (1 đúng + 3 nhiễu bằng tiếng Việt)
                    var options = new List<string> { currentCorrectAnswer };

                    // Lọc các từ khác trong bài học, lấy nghĩa tiếng Việt làm đáp án nhiễu
                    options.AddRange(currentLessonWords
                        .Where(w => w.English != currentLearnWord.English)
                        .Select(w => w.MainMeaningVi) // Đổi từ EnglishUpper sang MainMeaningVi
                        .Distinct()
                        .OrderBy(x => Guid.NewGuid())
                        .Take(3));

                    // 6. Đổ dữ liệu vào các nút bấm
                    PopulateAnswers(options);
                }
            }
            catch (Exception ex)
            {
                // Cải tiến phần catch: Thay vì nuốt lỗi, hiển thị lên để bạn dễ debug nếu có vấn đề khác
                MessageBox.Show("Lỗi khi tải câu hỏi: " + ex.Message, "Cảnh báo lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PopulateAnswers(List<string> options)
        {
            var shuffled = options.Distinct().OrderBy(x => Guid.NewGuid()).ToList();
            while (shuffled.Count < 4) shuffled.Add("---");
            btnAns1.Content = shuffled[0]; btnAns2.Content = shuffled[1];
            btnAns3.Content = shuffled[2]; btnAns4.Content = shuffled[3];
            btnAns1.IsEnabled = btnAns2.IsEnabled = btnAns3.IsEnabled = btnAns4.IsEnabled = true;
        }

        private void Answer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Button btn = sender as Button; string ans = btn.Content.ToString();
                if (activeGameType == GameType.MatchMeaningViEn || activeGameType == GameType.MatchImage) if (ans != "---") ReadEnglishTextRandomVoice(ans);

                if (ans == currentCorrectAnswer)
                {
                    currentLearnWord.ReviewCount++;
                    txtFeedback.Text = "✓ Chính xác!"; txtFeedback.Foreground = new SolidColorBrush(Colors.Green);
                    btnNextQuestion.Visibility = Visibility.Visible;
                    btnAns1.IsEnabled = btnAns2.IsEnabled = btnAns3.IsEnabled = btnAns4.IsEnabled = false;
                }
                else { txtFeedback.Text = "✗ Sai rồi, thử lại nhé!"; txtFeedback.Foreground = new SolidColorBrush(Colors.Red); }
            }
            catch { }
        }

        private void CheckMissingLetters_Click(object sender, RoutedEventArgs e)
        {
            if (txtMissingAnswer.Text.ToUpper().Trim() == currentCorrectAnswer) { currentLearnWord.ReviewCount++; txtFeedback.Text = "✓ Chính xác!"; txtFeedback.Foreground = new SolidColorBrush(Colors.Green); btnNextQuestion.Visibility = Visibility.Visible; }
            else { txtFeedback.Text = "✗ Sai rồi, hãy thử lại!"; txtFeedback.Foreground = new SolidColorBrush(Colors.Red); }
        }

        private void NextQuestion_Click(object sender, RoutedEventArgs e) { currentQuestionIndex++; LoadQuestion(); }

        // ================= BÀI KIỂM TRA (EXAM) =================
        private void LoadExamQuestion()
        {
            if (currentQuestionIndex >= totalQuestionsForSession) { FinishExam(); return; }

            txtExamProgress.Text = $"Câu {currentQuestionIndex + 1}/{totalQuestionsForSession}";
            btnExamAns1.IsEnabled = btnExamAns2.IsEnabled = btnExamAns3.IsEnabled = btnExamAns4.IsEnabled = true;
            btnExamAns1.Background = btnExamAns2.Background = btnExamAns3.Background = btnExamAns4.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6C5CE7"));
            btnExamSkip.Visibility = Visibility.Visible;
            ExamAudioIndicator.Visibility = Visibility.Collapsed;

            // 1. Gán từ vựng cho câu hiện tại (giữ nguyên của bạn)
            currentExamWord = questionPool[currentQuestionIndex];

            // 2. LOGIC TÚI XÁO TRỘN ĐẢM BẢO TỶ LỆ 
            if (examGameQueue.Count == 0)
            {
                List<GameType> tempExamGames = new List<GameType>
                    {
                       GameType.MatchMeaningEnVi, GameType.MatchMeaningEnVi,                             // 2 slot (20%)
                        GameType.MatchMeaningViEn,  GameType.MatchMeaningViEn,GameType.MatchMeaningViEn,  // 3 slot (30%)
                         //GameType.ListenSelectEnEn,// 1 slot (10%) - Nghe chọn TA
                        GameType.MissingLetters, GameType.MissingLetters, GameType.MissingLetters,    // 3 slot (30%) - Chính tả   
                         GameType.ListenSelectEnVi,  GameType.ListenSelectEnVi   // 2 slot (20%) - Nghe chọn TV
            };

                var shuffledExam = tempExamGames.OrderBy(x => Guid.NewGuid()).ToList();
                foreach (var g in shuffledExam)
                {
                    examGameQueue.Enqueue(g);
                }
            }

            // 3. Bốc game ra để làm
            activeGameType = examGameQueue.Dequeue();
            ExamAnswersGrid.Visibility = Visibility.Visible;
            MissingLettersExamPanel.Visibility = Visibility.Collapsed;
            if (activeGameType == GameType.MatchMeaningEnVi)
            {
                txtExamGameTitle.Text = "Nghĩa tiếng Việt là gì?"; txtExamQuestionText.Text = currentExamWord.EnglishUpper; currentCorrectAnswer = currentExamWord.MainMeaningVi;
                var options = new List<string> { currentCorrectAnswer };
                options.AddRange(currentLessonWords.Where(w => w.English != currentExamWord.English).Select(w => w.MainMeaningVi).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                PopulateExamAnswers(options);
            }
            else if (activeGameType == GameType.MatchMeaningViEn)
            {
                txtExamGameTitle.Text = "Chọn từ tiếng Anh tương ứng:"; txtExamQuestionText.Text = char.ToUpper(currentExamWord.MainMeaningVi[0]) + currentExamWord.MainMeaningVi.Substring(1); currentCorrectAnswer = currentExamWord.EnglishUpper;
                var options = new List<string> { currentCorrectAnswer };
                options.AddRange(currentLessonWords.Where(w => w.English != currentExamWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(2));
                var otherWordsFromOtherTopics = db.Topics.Where(t => t.Name != currentLearningTopic.Name).SelectMany(t => t.Words).Where(w => w.English != currentExamWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(1);
                options.AddRange(otherWordsFromOtherTopics);
                PopulateExamAnswers(options);
            }
            else if (activeGameType == GameType.ListenSelectEnEn)
            {
                txtExamGameTitle.Text = "Nghe và chọn từ chính xác"; txtExamQuestionText.Text = ""; ExamAudioIndicator.Visibility = Visibility.Visible; currentCorrectAnswer = currentExamWord.EnglishUpper;
                var options = new List<string> { currentCorrectAnswer };
                options.AddRange(currentLessonWords.Where(w => w.English != currentExamWord.English).Select(w => w.EnglishUpper).Distinct().OrderBy(x => Guid.NewGuid()).Take(3));
                PopulateExamAnswers(options);
            }
            else if (activeGameType == GameType.ListenSelectEnVi)
            {
                txtExamGameTitle.Text = "Nghe và chọn nghĩa tiếng Việt";
                txtExamQuestionText.Text = ""; // Ẩn chữ đi để ép nghe
                ExamAudioIndicator.Visibility = Visibility.Visible; // Hiện icon âm thanh
                currentCorrectAnswer = currentExamWord.MainMeaningVi; // ĐÁP ÁN ĐÚNG LÀ TIẾNG VIỆT

                // Tạo danh sách 4 đáp án (1 đúng + 3 nhiễu)
                var options = new List<string> { currentCorrectAnswer };
                options.AddRange(currentLessonWords
                    .Where(w => w.English != currentExamWord.English)
                    .Select(w => w.MainMeaningVi) // LẤY NGHĨA TIẾNG VIỆT LÀM ĐÁP ÁN NHIỄU
                    .Distinct()
                    .OrderBy(x => Guid.NewGuid())
                    .Take(3));

                PopulateExamAnswers(options);
            }
            else if (activeGameType == GameType.MissingLetters)
            {
                txtExamGameTitle.Text = "Nhập từ tiếng anh tương ứng:";
                txtMissingExamAnswer.Text = "";
                txtMissingExamAnswer.Foreground = new SolidColorBrush(Colors.Black);
                txtExamQuestionText.Text = currentExamWord.MainMeaningVi;
                ExamAudioIndicator.Visibility = Visibility.Collapsed;
                currentCorrectAnswer = currentExamWord.EnglishUpper;
                ExamAnswersGrid.Visibility = Visibility.Collapsed;
                MissingLettersExamPanel.Visibility = Visibility.Visible;
            }

            // GIẢM GIỜ THEO CÀI ĐẶT
            examTimeLeft = db.Settings.ExamTime;
            if (activeGameType == GameType.MissingLetters)
            {
                examTimeLeft = db.Settings.ExamTime * 2; // Nếu là game điền chữ thì gấp đôi thời gian
            }
            txtExamTimer.Text = examTimeLeft.ToString();
            examTimer.Start();
            // Nếu rơi vào 1 trong 2 game Nghe thì mới phát âm thanh
            if (activeGameType == GameType.ListenSelectEnEn || activeGameType == GameType.ListenSelectEnVi)
            {
                // LUÔN LUÔN truyền chữ tiếng Anh vào hàm đọc, bất kể đáp án đúng là Anh hay Việt
                ReadEnglishTextRandomVoice(currentExamWord.English);
                examAudioTimer.Start();
            }
        }

        private void PopulateExamAnswers(List<string> options)
        {
            var shuffled = options.Distinct().OrderBy(x => Guid.NewGuid()).ToList();
            while (shuffled.Count < 4) shuffled.Add("---");
            btnExamAns1.Content = shuffled[0]; btnExamAns2.Content = shuffled[1];
            btnExamAns3.Content = shuffled[2]; btnExamAns4.Content = shuffled[3];
        }

        private void ExamTimer_Tick(object sender, EventArgs e)
        {
            examTimeLeft--; txtExamTimer.Text = examTimeLeft.ToString();
            if (examTimeLeft <= 0) ProcessExamResult(null);
        }

        private void ExamAudioTimer_Tick(object sender, EventArgs e) { ReadEnglishTextRandomVoice(currentExamWord.English); }

        private void ExamAnswer_Click(object sender, RoutedEventArgs e) { ProcessExamResult(sender as Button); }
        private void ExamSkip_Click(object sender, RoutedEventArgs e) { ProcessExamResult(null); }

        private void ProcessExamResult(Button clickedBtn)
        {
            examTimer.Stop(); examAudioTimer.Stop();
            btnExamAns1.IsEnabled = btnExamAns2.IsEnabled = btnExamAns3.IsEnabled = btnExamAns4.IsEnabled = false;
            btnExamSkip.Visibility = Visibility.Collapsed;

            if (activeGameType == GameType.MissingLetters)
            {
                if (txtMissingExamAnswer.Text.ToUpper().Trim() == currentCorrectAnswer)
                {
                    txtMissingExamAnswer.Foreground = new SolidColorBrush(Colors.Green); examScore++;
                    ReadEnglishTextRandomVoice(currentCorrectAnswer);
                }
                else
                {
                    txtMissingExamAnswer.Foreground = new SolidColorBrush(Colors.Red);

                    if (!examWrongWords.ContainsKey(currentExamWord.EnglishUpper))
                    {
                        examWrongWords[currentExamWord.EnglishUpper] = new List<GameType> { activeGameType };
                    }
                    else
                    {
                        if (!examWrongWords[currentExamWord.EnglishUpper].Contains(activeGameType))
                        {
                            examWrongWords[currentExamWord.EnglishUpper].Add(activeGameType);
                        }
                    }
                }
            }
            else
            {
                Button correctBtn = null;
                if (btnExamAns1.Content.ToString() == currentCorrectAnswer) correctBtn = btnExamAns1;
                else if (btnExamAns2.Content.ToString() == currentCorrectAnswer) correctBtn = btnExamAns2;
                else if (btnExamAns3.Content.ToString() == currentCorrectAnswer) correctBtn = btnExamAns3;
                else if (btnExamAns4.Content.ToString() == currentCorrectAnswer) correctBtn = btnExamAns4;

                if (clickedBtn != null && clickedBtn.Content.ToString() == currentCorrectAnswer)
                {
                    clickedBtn.Background = new SolidColorBrush(Colors.Green); examScore++;
                    if (activeGameType == GameType.MatchMeaningViEn) ReadEnglishTextRandomVoice(currentCorrectAnswer);
                }
                else
                {
                    if (clickedBtn != null) clickedBtn.Background = new SolidColorBrush(Colors.Red);
                    if (correctBtn != null) correctBtn.Background = new SolidColorBrush(Colors.Green);

                    // LƯU TỪ SAI TRUY NGƯỢC
                    if (!examWrongWords.ContainsKey(currentExamWord.EnglishUpper))
                    {
                        examWrongWords[currentExamWord.EnglishUpper] = new List<GameType> { activeGameType };
                    }
                    else
                    {
                        if (!examWrongWords[currentExamWord.EnglishUpper].Contains(activeGameType))
                        {
                            examWrongWords[currentExamWord.EnglishUpper].Add(activeGameType);
                        }
                    }
                }
            }
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            t.Tick += (s, args) => { t.Stop(); currentQuestionIndex++; LoadExamQuestion(); };
            t.Start();
        }

        private void FinishExam()
        {
            examTimer.Stop(); examAudioTimer.Stop();
            lessonStopwatch.Stop(); // Dừng đếm
            ExamRunningPanel.Visibility = Visibility.Collapsed; ExamResultPanel.Visibility = Visibility.Visible;

            txtExamScore.Text = $"Điểm: {examScore}/{totalQuestionsForSession}";
            lstExamWrongWords.ItemsSource = null;
            if (examWrongWords.Count > 0) lstExamWrongWords.ItemsSource = HistoryRecord.SummaryWrongWords(examWrongWords);
            else lstExamWrongWords.ItemsSource = new List<string> { "Chúc mừng! Không có từ nào sai." };

            currentLearningTopic.TestCount++;
            currentLearningTopic.LastTestDate = DateTime.Now;

            // TỰ ĐỘNG TICK TỪ SAI Ở TAB QUẢN LÝ
            foreach (var w in currentLearningTopic.Words)
            {
                w.IsSelectedForLesson = examWrongWords.ContainsKey(w.EnglishUpper);
            }
            lstWordsInTopic.ItemsSource = null;
            lstWordsInTopic.ItemsSource = currentLearningTopic.Words;

            db.History.Add(new HistoryRecord
            {
                Date = DateTime.Now,
                Type = $"Kiểm Tra ({db.Settings.ExamTime}s/câu)",
                TotalWord = currentLearningTopic.TotalWords,
                LearnedWord = currentLessonWords.Count(),
                TotalTime = lessonStopwatch.Elapsed,
                TopicName = currentLearningTopic.Name,
                ScoreText = $"{examScore}/{totalQuestionsForSession} điểm",
                WrongWordsDic = examWrongWords
            });
            SaveLocalDatabase(); lstHistory.ItemsSource = GetAllHistoryRecords();
        }

        private void CloseExamResult_Click(object sender, RoutedEventArgs e)
        {
            ExamResultPanel.Visibility = Visibility.Collapsed; ExamSetupPanel.Visibility = Visibility.Visible;
            foreach (TabItem tab in MainTabControl.Items)
            {
                tab.IsEnabled = true;
            }
        }
        private void CancelExam_Click(object sender, RoutedEventArgs e)
        {
            examTimer.Stop(); examAudioTimer.Stop();
            lessonStopwatch.Stop(); // Dừng đếm
            ExamRunningPanel.Visibility = Visibility.Collapsed; ExamSetupPanel.Visibility = Visibility.Visible;
            foreach (TabItem tab in MainTabControl.Items)
            {
                tab.IsEnabled = true;
            }
            db.History.Add(new HistoryRecord
            {
                Date = DateTime.Now,
                Type = $"(HỦY) Kiểm Tra ({db.Settings.ExamTime}s/câu)",
                TotalWord = currentLearningTopic.TotalWords,
                LearnedWord = currentLessonWords.Count(),
                TotalTime = lessonStopwatch.Elapsed,
                TopicName = currentLearningTopic.Name,
                ScoreText = $"{examScore}/{totalQuestionsForSession} điểm",
                WrongWordsDic = examWrongWords
            });
            SaveLocalDatabase(); lstHistory.ItemsSource = GetAllHistoryRecords();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (ExamRunningPanel.Visibility == Visibility.Visible)
            {
                CancelExam_Click(null, null);
            }
        }
    }
}