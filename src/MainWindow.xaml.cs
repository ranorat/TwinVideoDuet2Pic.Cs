using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection; // ← これを追加
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using OpenCvSharp;
using OpenCvSharp.WpfExtensions;

namespace TwinVideoDuet2Pic.Cs
{
    public class MarkerViewModel
    {
        public int Index { get; set; }
        public string MarkerNameSave => $"M{Index + 1}保存";
        public string StatusText { get; set; } = "未設定";
    }

    public partial class MainWindow : System.Windows.Window
    {
        public const string VERSION = "1.0.4";

        private readonly MarkerData[] _markers = new MarkerData[5];
        private readonly List<MarkerViewModel> _markerViewModels = new List<MarkerViewModel>();

        private VideoCapture? _capLeft;
        private VideoCapture? _capRight;
        private Mat? _lastFrameLeft;
        private Mat? _lastFrameRight;
        private string? _filePathLeft;
        private string? _filePathRight;
        private string _fileBaseNameLeft = "left";
        private string _fileBaseNameRight = "right";

        private int _totalFramesLeft;
        private int _totalFramesRight;
        private double _fpsLeft = 30.0;
        private double _fpsRight = 30.0;

        private int _currentFrameLeft;
        private int _currentFrameRight;
        private int _currentAngleLeft;
        private int _currentAngleRight;

        private bool _isDraggingLeft;
        private bool _isDraggingRight;
        private bool _isPlayingLeft;
        private bool _isPlayingRight;
        private bool _isPlayingSync;

        private Stopwatch? _stopwatchLeft;
        private double _accumulatedSecondsLeft;
        private Stopwatch? _stopwatchRight;
        private double _accumulatedSecondsRight;
        private Stopwatch? _stopwatchSync;
        private double _accumulatedSecondsSync;

        private DispatcherTimer? _playTimerLeft;
        private DispatcherTimer? _playTimerRight;
        private DispatcherTimer? _playTimerSync;
        private double _playbackSpeedSync = 0.7; // 同時再生時のスピード（0.7倍速）

        private int _prevFrameIdxForSync;
        private string _lastSavedFilename = "";

        public MainWindow()
        {
            InitializeComponent();

            // 起動時に同時再生ボタンへ倍率とテキストを反映
            UpdateSyncPlayButtonText();
            // 起動時にバージョンを自動反映
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            string versionStr = version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0";
            
            TxtStatusVersion.Text = $"TwinVideoDuet2Pic.Cs v{versionStr} (.NET 10) | © 2026 ranorat (クリックしてライセンス表示)";

            for (int i = 0; i < 5; i++)
            {
                _markers[i] = new MarkerData();
                _markerViewModels.Add(new MarkerViewModel { Index = i });
            }
            MarkerItemsControl.ItemsSource = _markerViewModels;
        }

        private void UpdateSyncPlayButtonText()
        {
            if (BtnSyncPlay != null)
            {
                BtnSyncPlay.Content = $"同時 再生/一時停止 ({_playbackSpeedSync:0.0}x)";
            }
        }

        #region ファイル読込・セッター・ゲッター
        private void BtnLoadLeft_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) StopSyncPlay();
            LoadFileLeft();
        }

        private void BtnLoadRight_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) StopSyncPlay();
            LoadFileRight();
        }

        private void LoadFileLeft(string? filepath = null, bool isSubCall = false)
        {
            StopPlayLeft();
            if (string.IsNullOrEmpty(filepath))
            {
                var dlg = new OpenFileDialog { Title = "左の動画を選択", Filter = "動画 (*.mp4;*.ts;*.mpg;*.mpeg)|*.mp4;*.ts;*.mpg;*.mpeg" };
                if (dlg.ShowDialog() == true) filepath = dlg.FileName;
                else return;
            }

            if (!isSubCall)
            {
                ChkSyncSlider.IsChecked = false;
                foreach (var m in _markers) m.IsSaved = false;
                UpdateMarkerLabels();
            }

            _capLeft?.Dispose();
            _capLeft = new VideoCapture(filepath);
            if (!_capLeft.IsOpened())
            {
                if (!isSubCall) MessageBox.Show("動画を開けませんでした。", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _filePathLeft = filepath;
            _fileBaseNameLeft = Path.GetFileNameWithoutExtension(filepath);
            _totalFramesLeft = (int)_capLeft.Get(VideoCaptureProperties.FrameCount);
            _fpsLeft = _capLeft.Get(VideoCaptureProperties.Fps) > 0 ? _capLeft.Get(VideoCaptureProperties.Fps) : 30.0;

            SliderLeft.Maximum = Math.Max(0, _totalFramesLeft - 1);
            _currentFrameLeft = 0;
            _prevFrameIdxForSync = 0;
            SeekLeft(0);
            UpdateDiffDisplay();

            if (!isSubCall && _capRight == null && MessageBox.Show("確認", "もう一方にも同じ動画を読み込みますか？", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                LoadFileRight(filepath, true);
            }
        }

        private void LoadFileRight(string? filepath = null, bool isSubCall = false)
        {
            StopPlayRight();
            if (string.IsNullOrEmpty(filepath))
            {
                var dlg = new OpenFileDialog { Title = "右の動画を選択", Filter = "動画 (*.mp4;*.ts;*.mpg;*.mpeg)|*.mp4;*.ts;*.mpg;*.mpeg" };
                if (dlg.ShowDialog() == true) filepath = dlg.FileName;
                else return;
            }

            if (!isSubCall)
            {
                ChkSyncSlider.IsChecked = false;
                foreach (var m in _markers) m.IsSaved = false;
                UpdateMarkerLabels();
            }

            _capRight?.Dispose();
            _capRight = new VideoCapture(filepath);
            if (!_capRight.IsOpened())
            {
                if (!isSubCall) MessageBox.Show("動画を開けませんでした。", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _filePathRight = filepath;
            _fileBaseNameRight = Path.GetFileNameWithoutExtension(filepath);
            _totalFramesRight = (int)_capRight.Get(VideoCaptureProperties.FrameCount);
            _fpsRight = _capRight.Get(VideoCaptureProperties.Fps) > 0 ? _capRight.Get(VideoCaptureProperties.Fps) : 30.0;

            SliderRight.Maximum = Math.Max(0, _totalFramesRight - 1);
            _currentFrameRight = 0;
            SeekRight(0);
            UpdateDiffDisplay();

            if (!isSubCall && _capLeft == null && MessageBox.Show("確認", "もう一方にも同じ動画を読み込みますか？", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                LoadFileLeft(filepath, true);
            }
        }
        #endregion

        #region シーク・フレーム表示・同期制御
        private int GetMaxMovableRange(int reqIdx, bool isLeft)
        {
            if (ChkSyncSlider.IsChecked != true) return reqIdx;
            var otherCap = isLeft ? _capRight : _capLeft;
            if (otherCap == null) return reqIdx;

            int diff = _currentFrameLeft - _currentFrameRight;
            if (isLeft)
            {
                int tr = reqIdx - diff;
                if (tr < 0) return diff;
                if (tr >= _totalFramesRight) return _totalFramesRight - 1 + diff;
            }
            else
            {
                int tl = reqIdx + diff;
                if (tl < 0) return -diff;
                if (tl >= _totalFramesLeft) return _totalFramesLeft - 1 - diff;
            }
            return reqIdx;
        }

        private void SeekLeft(int frameIdx, bool fromSync = false)
        {
            if (_capLeft == null) return;
            if (!fromSync && ChkSyncSlider.IsChecked == true)
                frameIdx = GetMaxMovableRange(frameIdx, true);

            _currentFrameLeft = Math.Max(0, Math.Min(frameIdx, _totalFramesLeft - 1));
            _capLeft.Set(VideoCaptureProperties.PosFrames, _currentFrameLeft);

            using var frame = new Mat();
            if (_capLeft.Read(frame) && !frame.Empty())
            {
                _lastFrameLeft?.Dispose();
                _lastFrameLeft = frame.Clone();
                DisplayFrameLeft();
            }

            if (!_isDraggingLeft) SliderLeft.Value = _currentFrameLeft;
            UpdateTimeControlLeft();

            if (!fromSync && ChkSyncSlider.IsChecked == true && _capRight != null)
            {
                int delta = _currentFrameLeft - _prevFrameIdxForSync;
                int targetOtherIdx = _currentFrameRight + delta;
                SeekRight(targetOtherIdx, true);
            }
            _prevFrameIdxForSync = _currentFrameLeft;
        }

        
private void SeekRight(int frameIdx, bool fromSync = false)
{
    if (_capRight == null) return;
    if (!fromSync && ChkSyncSlider.IsChecked == true)
        frameIdx = GetMaxMovableRange(frameIdx, false);

    // ★ 変更前のフレーム位置を保持しておく
    int oldFrameRight = _currentFrameRight;

    _currentFrameRight = Math.Max(0, Math.Min(frameIdx, _totalFramesRight - 1));
    _capRight.Set(VideoCaptureProperties.PosFrames, _currentFrameRight);

    using var frame = new Mat();
    if (_capRight.Read(frame) && !frame.Empty())
    {
        _lastFrameRight?.Dispose();
        _lastFrameRight = frame.Clone();
        DisplayFrameRight();
    }

    if (!_isDraggingRight) SliderRight.Value = _currentFrameRight;
    UpdateTimeControlRight();

    // ★ 右から左へ同期を伝播させる（右が動いた差分（delta）だけ左も同じ方向に動かす）
    if (!fromSync && ChkSyncSlider.IsChecked == true && _capLeft != null)
    {
        int delta = _currentFrameRight - oldFrameRight;
        int targetLeftIdx = _currentFrameLeft + delta;
        SeekLeft(targetLeftIdx, true);
    }
}


        private void DisplayFrameLeft()
        {
            if (_lastFrameLeft == null) return;
            using var ft = _lastFrameLeft.Clone();
            ApplyOverlayAndRotate(ft, _currentAngleLeft, ChkGrid.IsChecked == true && !IsAnyPlaying());
            
            Mat displayMat = ft;
            bool needDispose = false;
            if (IsAnyPlaying() && ft.Cols > 960)
            {
                double scale = 960.0 / ft.Cols;
                displayMat = new Mat();
                Cv2.Resize(ft, displayMat, new OpenCvSharp.Size(960, (int)(ft.Rows * scale)), 0, 0, InterpolationFlags.Nearest);
                needDispose = true;
            }

            ImageLeft.Source = displayMat.ToWriteableBitmap();
            if (needDispose) displayMat.Dispose();
        }

        private void DisplayFrameRight()
        {
            if (_lastFrameRight == null) return;
            using var ft = _lastFrameRight.Clone();
            ApplyOverlayAndRotate(ft, _currentAngleRight, ChkGrid.IsChecked == true && !IsAnyPlaying());
            
            Mat displayMat = ft;
            bool needDispose = false;
            if (IsAnyPlaying() && ft.Cols > 960)
            {
                double scale = 960.0 / ft.Cols;
                displayMat = new Mat();
                Cv2.Resize(ft, displayMat, new OpenCvSharp.Size(960, (int)(ft.Rows * scale)), 0, 0, InterpolationFlags.Nearest);
                needDispose = true;
            }

            ImageRight.Source = displayMat.ToWriteableBitmap();
            if (needDispose) displayMat.Dispose();
        }

        private void ApplyOverlayAndRotate(Mat frame, int angle, bool showGrid)
        {
            if (showGrid)
            {
                int h = frame.Rows, w = frame.Cols;
                var color = new Scalar(128, 255, 0);
                Cv2.Line(frame, w / 3, 0, w / 3, h, color, 1, LineTypes.AntiAlias);
                Cv2.Line(frame, (w * 2) / 3, 0, (w * 2) / 3, h, color, 1, LineTypes.AntiAlias);
                Cv2.Line(frame, 0, h / 3, w, h / 3, color, 1, LineTypes.AntiAlias);
                Cv2.Line(frame, 0, (h * 2) / 3, w, (h * 2) / 3, color, 1, LineTypes.AntiAlias);
                Cv2.Line(frame, w / 2, 0, w / 2, h, new Scalar(255, 0, 0), 1, LineTypes.AntiAlias);
            }

            if (angle == 90) Cv2.Rotate(frame, frame, RotateFlags.Rotate90Clockwise);
            else if (angle == 180) Cv2.Rotate(frame, frame, RotateFlags.Rotate180);
            else if (angle == 270) Cv2.Rotate(frame, frame, RotateFlags.Rotate90Counterclockwise);
        }

        private void UpdateTimeControlLeft()
        {
            int sec = (int)(_currentFrameLeft / (_fpsLeft > 0 ? _fpsLeft : 30.0));
            if (IsAnyPlaying())
            {
                TxtTimeLeft.Text = $"{sec / 60:D2}:{sec % 60:D2}";
            }
            else
            {
                TxtTimeLeft.Text = $"{sec / 60:D2}:{sec % 60:D2} (Frame: {_currentFrameLeft})";
            }
            UpdateDiffDisplay();
        }

        private void UpdateTimeControlRight()
        {
            int sec = (int)(_currentFrameRight / (_fpsRight > 0 ? _fpsRight : 30.0));
            if (IsAnyPlaying())
            {
                TxtTimeRight.Text = $"{sec / 60:D2}:{sec % 60:D2}";
            }
            else
            {
                TxtTimeRight.Text = $"{sec / 60:D2}:{sec % 60:D2} (Frame: {_currentFrameRight})";
            }
            UpdateDiffDisplay();
        }

        private void UpdateDiffDisplay()
        {
            if (IsAnyPlaying())
            {
                TxtDiff.Text = "時間差: -- ms (再生中)";
                return;
            }

            int diff = _currentFrameLeft - _currentFrameRight;
            double fps = _fpsLeft > 0 ? _fpsLeft : 30.0;
            TxtDiff.Text = $"時間差: {(int)((diff / fps) * 1000)} ms (フレーム差: L {(diff >= 0 ? "+" : "")}{diff})";
        }
        #endregion

        #region 再生・コマ送り・回転コントロール
        private bool CheckAndDisableSync(string actionName)
        {
            if (ChkSyncSlider.IsChecked == true)
            {
                if (MessageBox.Show($"{actionName}を実行します。スライダー同期のチェックを外しますか？", "確認", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    ChkSyncSlider.IsChecked = false;
                    return true;
                }
                return false;
            }
            return true;
        }

        private void BtnPlayLeft_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) { StopSyncPlay(); return; }
            if (!CheckAndDisableSync("再生")) return;
            if (_isPlayingLeft) StopPlayLeft();
            else StartPlayLeft();
        }

        private void StartPlayLeft()
        {
            if (_totalFramesLeft > 0 && _currentFrameLeft >= _totalFramesLeft - 1) return;
            StopSyncPlay();
            _isPlayingLeft = true;

            _stopwatchLeft = Stopwatch.StartNew();
            _accumulatedSecondsLeft = 0;

            _playTimerLeft = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _playTimerLeft.Tick += (s, ev) =>
            {
                if (_capLeft == null || !_isPlayingLeft) return;

                double elapsed = _stopwatchLeft.Elapsed.TotalSeconds;
                _stopwatchLeft.Restart();
                _accumulatedSecondsLeft += elapsed;

                double targetFrames = _accumulatedSecondsLeft * _fpsLeft;
                int framesToAdvance = (int)targetFrames;

                if (framesToAdvance > 0)
                {
                    _accumulatedSecondsLeft -= framesToAdvance / _fpsLeft;

                    for (int i = 0; i < framesToAdvance; i++)
                    {
                        _currentFrameLeft++;
                        if (_currentFrameLeft >= _totalFramesLeft)
                        {
                            StopPlayLeft();
                            return;
                        }

                        using var frame = new Mat();
                        if (_capLeft.Read(frame) && !frame.Empty())
                        {
                            _lastFrameLeft?.Dispose();
                            _lastFrameLeft = frame.Clone();
                        }
                    }

                    DisplayFrameLeft();
                    if (!_isDraggingLeft) SliderLeft.Value = _currentFrameLeft;
                    UpdateTimeControlLeft();
                }
            };
            _playTimerLeft.Start();
            UpdateDiffDisplay();
        }

        private void StopPlayLeft()
        {
            _isPlayingLeft = false;
            _playTimerLeft?.Stop();
            _stopwatchLeft?.Stop();

            if (_capLeft != null)
            {
                _capLeft.Set(VideoCaptureProperties.PosFrames, _currentFrameLeft);
                using var frame = new Mat();
                if (_capLeft.Read(frame) && !frame.Empty())
                {
                    _lastFrameLeft?.Dispose();
                    _lastFrameLeft = frame.Clone();
                }
            }
            DisplayFrameLeft();
            UpdateTimeControlLeft();
            RunSbsAnalysis();
        }

        private void BtnPlayRight_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) { StopSyncPlay(); return; }
            if (!CheckAndDisableSync("再生")) return;
            if (_isPlayingRight) StopPlayRight();
            else StartPlayRight();
        }

        private void StartPlayRight()
        {
            if (_totalFramesRight > 0 && _currentFrameRight >= _totalFramesRight - 1) return;
            StopSyncPlay();
            _isPlayingRight = true;

            _stopwatchRight = Stopwatch.StartNew();
            _accumulatedSecondsRight = 0;

            _playTimerRight = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _playTimerRight.Tick += (s, ev) =>
            {
                if (_capRight == null || !_isPlayingRight) return;

                double elapsed = _stopwatchRight.Elapsed.TotalSeconds;
                _stopwatchRight.Restart();
                _accumulatedSecondsRight += elapsed;

                double targetFrames = _accumulatedSecondsRight * _fpsRight;
                int framesToAdvance = (int)targetFrames;

                if (framesToAdvance > 0)
                {
                    _accumulatedSecondsRight -= framesToAdvance / _fpsRight;

                    for (int i = 0; i < framesToAdvance; i++)
                    {
                        _currentFrameRight++;
                        if (_currentFrameRight >= _totalFramesRight)
                        {
                            StopPlayRight();
                            return;
                        }

                        using var frame = new Mat();
                        if (_capRight.Read(frame) && !frame.Empty())
                        {
                            _lastFrameRight?.Dispose();
                            _lastFrameRight = frame.Clone();
                        }
                    }

                    DisplayFrameRight();
                    if (!_isDraggingRight) SliderRight.Value = _currentFrameRight;
                    UpdateTimeControlRight();
                }
            };
            _playTimerRight.Start();
            UpdateDiffDisplay();
        }

        private void StopPlayRight()
        {
            _isPlayingRight = false;
            _playTimerRight?.Stop();
            _stopwatchRight?.Stop();

            if (_capRight != null)
            {
                _capRight.Set(VideoCaptureProperties.PosFrames, _currentFrameRight);
                using var frame = new Mat();
                if (_capRight.Read(frame) && !frame.Empty())
                {
                    _lastFrameRight?.Dispose();
                    _lastFrameRight = frame.Clone();
                }
            }
            DisplayFrameRight();
            UpdateTimeControlRight();
            RunSbsAnalysis();
        }

        private void BtnPrevLeft_Click(object sender, RoutedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); if (CheckAndDisableSync("コマ戻し") && _currentFrameLeft > 0) { SeekLeft(_currentFrameLeft - 1); RunSbsAnalysis(); } }
        private void BtnNextLeft_Click(object sender, RoutedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); if (CheckAndDisableSync("コマ送り") && _currentFrameLeft < _totalFramesLeft - 1) { SeekLeft(_currentFrameLeft + 1); RunSbsAnalysis(); } }
        private void BtnPrevRight_Click(object sender, RoutedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); if (CheckAndDisableSync("コマ戻し") && _currentFrameRight > 0) { SeekRight(_currentFrameRight - 1); RunSbsAnalysis(); } }
        private void BtnNextRight_Click(object sender, RoutedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); if (CheckAndDisableSync("コマ送り") && _currentFrameRight < _totalFramesRight - 1) { SeekRight(_currentFrameRight + 1); RunSbsAnalysis(); } }

        private void BtnSyncPlay_Click(object sender, RoutedEventArgs e)
        {
            if (!CheckAndDisableSync("再生")) return;
            if (_isPlayingSync) StopSyncPlay();
            else StartSyncPlay();
        }

        private void StartSyncPlay()
        {
            StopPlayLeft();
            StopPlayRight();
            if ((_totalFramesLeft > 0 && _currentFrameLeft >= _totalFramesLeft - 1) ||
                (_totalFramesRight > 0 && _currentFrameRight >= _totalFramesRight - 1)) return;

            _isPlayingSync = true;
            _stopwatchSync = Stopwatch.StartNew();
            _accumulatedSecondsSync = 0;

            _playTimerSync = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _playTimerSync.Tick += (s, ev) =>
            {
                if ((_capLeft == null && _capRight == null) || !_isPlayingSync) return;

                double elapsed = _stopwatchSync.Elapsed.TotalSeconds;
                _stopwatchSync.Restart();
                _accumulatedSecondsSync += elapsed;

                double targetFrames = _accumulatedSecondsSync * _fpsLeft * _playbackSpeedSync;
                int framesToAdvance = (int)targetFrames;

                if (framesToAdvance > 0)
                {
                    _accumulatedSecondsSync -= framesToAdvance / (_fpsLeft * _playbackSpeedSync);

                    for (int i = 0; i < framesToAdvance; i++)
                    {
                        bool advanced = false;
                        if (_capLeft != null && _currentFrameLeft < _totalFramesLeft - 1)
                        {
                            _currentFrameLeft++;
                            using var fL = new Mat();
                            if (_capLeft.Read(fL) && !fL.Empty())
                            {
                                _lastFrameLeft?.Dispose();
                                _lastFrameLeft = fL.Clone();
                            }
                            advanced = true;
                        }
                        if (_capRight != null && _currentFrameRight < _totalFramesRight - 1)
                        {
                            _currentFrameRight++;
                            using var fR = new Mat();
                            if (_capRight.Read(fR) && !fR.Empty())
                            {
                                _lastFrameRight?.Dispose();
                                _lastFrameRight = fR.Clone();
                            }
                            advanced = true;
                        }

                        if (!advanced)
                        {
                            StopSyncPlay();
                            return;
                        }
                    }

                    DisplayFrameLeft();
                    DisplayFrameRight();
                    if (!_isDraggingLeft) SliderLeft.Value = _currentFrameLeft;
                    if (!_isDraggingRight) SliderRight.Value = _currentFrameRight;
                    UpdateTimeControlLeft();
                    UpdateTimeControlRight();

                    if (!IsAnyPlaying()) StopSyncPlay();
                }
            };
            _playTimerSync.Start();
            UpdateDiffDisplay();
        }

        private void StopSyncPlay()
        {
            _isPlayingSync = false;
            _playTimerSync?.Stop();
            _stopwatchSync?.Stop();

            if (_capLeft != null) { _capLeft.Set(VideoCaptureProperties.PosFrames, _currentFrameLeft); using var f = new Mat(); if (_capLeft.Read(f) && !f.Empty()) { _lastFrameLeft?.Dispose(); _lastFrameLeft = f.Clone(); } }
            if (_capRight != null) { _capRight.Set(VideoCaptureProperties.PosFrames, _currentFrameRight); using var f = new Mat(); if (_capRight.Read(f) && !f.Empty()) { _lastFrameRight?.Dispose(); _lastFrameRight = f.Clone(); } }

            DisplayFrameLeft();
            DisplayFrameRight();
            UpdateTimeControlLeft();
            UpdateTimeControlRight();
            RunSbsAnalysis();
        }

        private void BtnSyncPrev_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) StopSyncPlay();
            StopPlayLeft(); StopPlayRight();
            if (_currentFrameLeft > 0 && _currentFrameRight > 0)
            {
                if (ChkSyncSlider.IsChecked == true) SeekLeft(_currentFrameLeft - 1);
                else
                {
                    SeekLeft(Math.Max(0, _currentFrameLeft - 1));
                    SeekRight(Math.Max(0, _currentFrameRight - 1));
                }
                RunSbsAnalysis();
            }
        }

        private void BtnSyncNext_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) StopSyncPlay();
            StopPlayLeft(); StopPlayRight();
            if (_currentFrameLeft < _totalFramesLeft - 1 && _currentFrameRight < _totalFramesRight - 1)
            {
                if (ChkSyncSlider.IsChecked == true) SeekLeft(_currentFrameLeft + 1);
                else
                {
                    SeekLeft(Math.Min(_totalFramesLeft - 1, _currentFrameLeft + 1));
                    SeekRight(Math.Min(_totalFramesRight - 1, _currentFrameRight + 1));
                }
                RunSbsAnalysis();
            }
        }

        private void BtnRotateLeft_Click(object sender, RoutedEventArgs e) 
        { 
            if (_isPlayingSync) StopSyncPlay();
            _currentAngleLeft = (_currentAngleLeft - 90 + 360) % 360; 
            _currentAngleRight = (_currentAngleRight - 90 + 360) % 360; 
            SeekLeft(_currentFrameLeft); 
            SeekRight(_currentFrameRight); 
            RunSbsAnalysis(); 
        }

        private void BtnRotateRight_Click(object sender, RoutedEventArgs e) 
        { 
            if (_isPlayingSync) StopSyncPlay();
            _currentAngleLeft = (_currentAngleLeft + 90) % 360; 
            _currentAngleRight = (_currentAngleRight + 90) % 360; 
            SeekLeft(_currentFrameLeft); 
            SeekRight(_currentFrameRight); 
            RunSbsAnalysis(); 
        }
        #endregion

        #region マーカー・スライダー操作
        private void SliderLeft_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (_isDraggingLeft) SeekLeft((int)e.NewValue); }
        private void SliderLeft_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); _isDraggingLeft = true; }
        private void SliderLeft_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) { _isDraggingLeft = false; SeekLeft((int)SliderLeft.Value); RunSbsAnalysis(); }

        private void SliderRight_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (_isDraggingRight) SeekRight((int)e.NewValue); }
        private void SliderRight_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e) { if (_isPlayingSync) StopSyncPlay(); _isDraggingRight = true; }
        private void SliderRight_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) { _isDraggingRight = false; SeekRight((int)SliderRight.Value); RunSbsAnalysis(); }

        private void BtnSaveMarker_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int idx))
            {
                _markers[idx].FrameL = _currentFrameLeft;
                _markers[idx].FrameR = _currentFrameRight;
                _markers[idx].IsSaved = true;
                UpdateMarkerLabels();
            }
        }

        private void BtnLoadMarker_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int idx))
            {
                if (_markers[idx].IsSaved)
                {
                    if (!CheckAndDisableSync("フレームマーカー読込")) return;
                    StopSyncPlay(); StopPlayLeft(); StopPlayRight();
                    SeekLeft(_markers[idx].FrameL);
                    SeekRight(_markers[idx].FrameR);
                    RunSbsAnalysis();
                }
            }
        }

        private void BtnClearMarker_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int idx))
            {
                _markers[idx].IsSaved = false;
                UpdateMarkerLabels();
            }
        }

        private void UpdateMarkerLabels()
        {
            for (int i = 0; i < 5; i++)
            {
                _markerViewModels[i].StatusText = _markers[i].IsSaved 
                    ? $"L:f{_markers[i].FrameL} / R:f{_markers[i].FrameR}" 
                    : "未設定";
            }
            MarkerItemsControl.Items.Refresh();
        }
        #endregion

        #region その他の機能（入れ替え・スナップショット・SBS評価）
        private void BtnSwap_Click(object sender, RoutedEventArgs e)
        {
            if (_isPlayingSync) StopSyncPlay();
            if (ChkSyncSlider.IsChecked == true && MessageBox.Show("左右入れ替えを実行します。スライダー同期のチェックを外しますか？", "確認", MessageBoxButton.YesNo) == MessageBoxResult.No)
                return;
            ChkSyncSlider.IsChecked = false;

            string? pL = _filePathLeft, pR = _filePathRight;
            int iL = _currentFrameLeft, iR = _currentFrameRight;

            foreach (var m in _markers)
            {
                if (m.IsSaved) (m.FrameL, m.FrameR) = (m.FrameR, m.FrameL);
            }
            UpdateMarkerLabels();

            if (pR != null) { LoadFileRight(pL, true); SeekRight(iL); }
            if (pL != null) { LoadFileLeft(pR, true); SeekLeft(iR); }
        }

        private void BtnSaveSnapshots_Click(object sender, RoutedEventArgs e)
        {
            if (_capLeft == null && _capRight == null) return;
            var dlg = new SaveFileDialog { Filter = "PNG画像 (*.png)|*.png", FileName = $"{_lastSavedFilename}.png" };
            if (dlg.ShowDialog() == true)
            {
                string dir = Path.GetDirectoryName(dlg.FileName) ?? "";
                string baseName = Path.GetFileNameWithoutExtension(dlg.FileName);
                _lastSavedFilename = baseName;

                if (_capLeft != null && _lastFrameLeft != null)
                {
                    using var f = GetRotatedFrame(_lastFrameLeft, _currentAngleLeft);
                    Cv2.ImWrite(Path.Combine(dir, $"{baseName}_{_fileBaseNameLeft}[{_currentFrameLeft}].png"), f);
                }
                if (_capRight != null && _lastFrameRight != null)
                {
                    using var f = GetRotatedFrame(_lastFrameRight, _currentAngleRight);
                    Cv2.ImWrite(Path.Combine(dir, $"{baseName}_{_fileBaseNameRight}[{_currentFrameRight}].png"), f);
                }
            }
        }

        private Mat GetRotatedFrame(Mat frame, int angle)
        {
            var clone = frame.Clone();
            if (angle == 90) Cv2.Rotate(clone, clone, RotateFlags.Rotate90Clockwise);
            else if (angle == 180) Cv2.Rotate(clone, clone, RotateFlags.Rotate180);
            else if (angle == 270) Cv2.Rotate(clone, clone, RotateFlags.Rotate90Counterclockwise);
            return clone;
        }

        private bool IsAnyPlaying() => _isPlayingSync || _isPlayingLeft || _isPlayingRight;

        private void ChkSyncSlider_Checked(object sender, RoutedEventArgs e)
        {
            StopSyncPlay(); StopPlayLeft(); StopPlayRight();
        }

        private void ChkGrid_Changed(object sender, RoutedEventArgs e)
        {
            DisplayFrameLeft();
            DisplayFrameRight();
        }

        private void ChkSbsEnabled_Changed(object sender, RoutedEventArgs e) => RunSbsAnalysis();
        private void BtnResetBaseline_Click(object sender, RoutedEventArgs e) { TxtBaseline.Text = "6.5"; RunSbsAnalysis(); }
        private void TxtBaseline_LostFocus(object sender, RoutedEventArgs e) => RunSbsAnalysis();

        private double GetBaselineVal()
        {
            if (double.TryParse(TxtBaseline.Text, out double val))
            {
                return Math.Clamp(val, 1.0, 50.0);
            }
            return 6.5;
        }

        private void RunSbsAnalysis()
        {
            if (ChkSbsEnabled.IsChecked != true || IsAnyPlaying() || _lastFrameLeft == null || _lastFrameRight == null)
            {
                ResetSbsScores();
                return;
            }

            double baseline = GetBaselineVal();
            TxtBaseline.Text = baseline.ToString("0.0");

            using var fl = GetRotatedFrame(_lastFrameLeft, _currentAngleLeft);
            using var fr = GetRotatedFrame(_lastFrameRight, _currentAngleRight);

            Mat procL = fl, procR = fr;
            if (fl.Cols > 800)
            {
                double scale = 800.0 / fl.Cols;
                procL = new Mat(); procR = new Mat();
                Cv2.Resize(fl, procL, new OpenCvSharp.Size(800, (int)(fl.Rows * scale)), 0, 0, InterpolationFlags.Area);
                Cv2.Resize(fr, procR, new OpenCvSharp.Size(800, (int)(fr.Rows * scale)), 0, 0, InterpolationFlags.Area);
            }

            var scores = CalculateThreeSbsAffinities(procL, procR, baseline);

            LblScoreHorizontal.Text = $"①水平移動: {scores["horizontal"]:0.0}%";
            LblScoreHorizontal.Foreground = scores["horizontal"] >= 70 ? System.Windows.Media.Brushes.Red : (scores["horizontal"] >= 40 ? System.Windows.Media.Brushes.Yellow : System.Windows.Media.Brushes.White);

            LblScoreCameraRot.Text = $"②カメラ回転: {scores["camera_rot"]:0.0}%";
            LblScoreCameraRot.Foreground = scores["camera_rot"] >= 70 ? System.Windows.Media.Brushes.Red : (scores["camera_rot"] >= 40 ? System.Windows.Media.Brushes.Yellow : System.Windows.Media.Brushes.White);

            LblScoreObjRot.Text = $"③物体回転: {scores["obj_rot"]:0.0}%";
            LblScoreObjRot.Foreground = scores["obj_rot"] >= 70 ? System.Windows.Media.Brushes.Red : (scores["obj_rot"] >= 40 ? System.Windows.Media.Brushes.Yellow : System.Windows.Media.Brushes.White);

            if (procL != fl) { procL.Dispose(); procR.Dispose(); }
        }

        private void ResetSbsScores()
        {
            LblScoreHorizontal.Text = "①水平移動: 0.0%"; LblScoreHorizontal.Foreground = System.Windows.Media.Brushes.White;
            LblScoreCameraRot.Text = "②カメラ回転: 0.0%"; LblScoreCameraRot.Foreground = System.Windows.Media.Brushes.White;
            LblScoreObjRot.Text = "③物体回転: 0.0%"; LblScoreObjRot.Foreground = System.Windows.Media.Brushes.White;
        }

        private Dictionary<string, double> CalculateThreeSbsAffinities(Mat frameL, Mat frameR, double baselineCm = 6.5)
        {
            var scores = new Dictionary<string, double> { { "horizontal", 0.0 }, { "camera_rot", 0.0 }, { "obj_rot", 0.0 } };
            int imgHeight = frameL.Rows, imgWidth = frameL.Cols;

            double ratio = baselineCm / 6.5;
            double maxYDisp = imgHeight * 0.02;
            double maxXDisp = imgWidth * 0.05 * ratio;

            using var grayL = new Mat(); using var grayR = new Mat();
            Cv2.CvtColor(frameL, grayL, ColorConversionCodes.BGR2GRAY);
            Cv2.CvtColor(frameR, grayR, ColorConversionCodes.BGR2GRAY);

            using var orb = ORB.Create(1500);

            using var desL = new Mat();
            using var desR = new Mat();
            orb.DetectAndCompute(grayL, null, out var kpL, desL);
            orb.DetectAndCompute(grayR, null, out var kpR, desR);

            if (desL.Empty() || desR.Empty() || kpL.Length < 10 || kpR.Length < 10) return scores;

            using var matcher = new BFMatcher(NormTypes.Hamming, crossCheck: true);
            var matches = matcher.Match(desL, desR);
            if (matches.Length == 0) return scores;

            var validMatches = new List<(double diffX, Point2f ptL, Point2f ptR)>();
            foreach (var m in matches)
            {
                if (m.Distance > 40) continue;
                var ptL = kpL[m.QueryIdx].Pt;
                var ptR = kpR[m.TrainIdx].Pt;

                double diffY = Math.Abs(ptL.Y - ptR.Y);
                double diffX = ptL.X - ptR.X;

                if (diffY < maxYDisp && Math.Abs(diffX) < maxXDisp)
                {
                    validMatches.Add((diffX, ptL, ptR));
                }
            }

            if (validMatches.Count == 0) return scores;

            var diffsX = validMatches.Select(x => x.diffX).ToList();
            int totalMatchesCount = matches.Length;

            double meanX = diffsX.Average();
            double stdX = Math.Sqrt(diffsX.Average(v => Math.Pow(v - meanX, 2)));

            if (stdX < imgWidth * 0.01 && Math.Abs(meanX) > imgWidth * 0.002)
            {
                scores["horizontal"] = ((double)validMatches.Count / totalMatchesCount) * 100.0;
            }
            else
            {
                double penalty = Math.Max(0.0, 1.0 - (stdX / (imgWidth * 0.03)));
                scores["horizontal"] = ((double)validMatches.Count / totalMatchesCount) * 100.0 * penalty;
            }

            bool hasDepthVariation = diffsX.Min() < 0 && diffsX.Max() > 0;
            scores["camera_rot"] = ((double)validMatches.Count / totalMatchesCount) * 100.0 * (hasDepthVariation ? 1.0 : 0.5);

            int backgroundMatches = diffsX.Count(dx => Math.Abs(dx) < imgWidth * 0.002);
            int objectMatches = validMatches.Count - backgroundMatches;

            scores["obj_rot"] = (backgroundMatches > 5 && objectMatches > 5)
                ? ((double)validMatches.Count / totalMatchesCount) * 100.0
                : ((double)validMatches.Count / totalMatchesCount) * 100.0 * 0.4;

            foreach (var k in scores.Keys.ToList())
            {
                scores[k] = Math.Round(Math.Clamp(scores[k], 0.0, 100.0), 1);
            }

            return scores;
        }

        private void BtnExtractHorizontal_Click(object sender, RoutedEventArgs e) => ExtractOptimalParallax("horizontal");
        private void BtnExtractCameraRot_Click(object sender, RoutedEventArgs e) => ExtractOptimalParallax("camera_rot");
        private void BtnExtractObjRot_Click(object sender, RoutedEventArgs e) => ExtractOptimalParallax("obj_rot");

        private void ExtractOptimalParallax(string targetKey)
        {
            if (ChkSbsEnabled.IsChecked != true)
            {
                MessageBox.Show("「SBS評価を有効にする」にチェックが入っていません。", "情報", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (IsAnyPlaying() || _lastFrameLeft == null || _lastFrameRight == null) return;

            using var fl = GetRotatedFrame(_lastFrameLeft, _currentAngleLeft);
            using var fr = GetRotatedFrame(_lastFrameRight, _currentAngleRight);

            Mat procL = fl, procR = fr;
            if (fl.Cols > 800)
            {
                double scale = 800.0 / fl.Cols;
                procL = new Mat(); procR = new Mat();
                Cv2.Resize(fl, procL, new OpenCvSharp.Size(800, (int)(fl.Rows * scale)), 0, 0, InterpolationFlags.Area);
                Cv2.Resize(fr, procR, new OpenCvSharp.Size(800, (int)(fr.Rows * scale)), 0, 0, InterpolationFlags.Area);
            }

            double bestParallax = 6.5;
            double maxScore = -1.0;

            for (double p = 1.0; p <= 50.1; p += 0.5)
            {
                double pVal = Math.Round(p, 1);
                var scores = CalculateThreeSbsAffinities(procL, procR, pVal);
                double currentScore = scores[targetKey];

                if (currentScore > maxScore)
                {
                    maxScore = currentScore;
                    bestParallax = pVal;
                }
            }

            TxtBaseline.Text = bestParallax.ToString("0.0");
            RunSbsAnalysis();

            if (procL != fl) { procL.Dispose(); procR.Dispose(); }
        }
        #endregion

        private void StatusBar_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var aboutWin = new AboutWindow();
            aboutWin.Owner = this;
            aboutWin.ShowDialog();
        }

    }

    public class MarkerData
    {
        public int FrameL { get; set; }
        public int FrameR { get; set; }
        public bool IsSaved { get; set; }
    }
}
