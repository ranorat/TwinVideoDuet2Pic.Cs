using System.Reflection;
using System.Windows;

namespace TwinVideoDuet2Pic.Cs
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();

            // .csproj の Version から動的に取得
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            string versionStr = version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : "1.0";
            
            TxtVersionInfo.Text = $"Version {versionStr} | © 2026 ranorat";

            // ライセンス文言
            TxtLicense.Text = 
"==================================================\n" +
" 使用ライブラリ・オープンソースライセンス情報\n" +
"==================================================\n\n" +
"1. OpenCvSharp\n" +
"--------------------------------------------------\n" +
"OpenCvSharp is licensed under the MIT License:\n\n" +
"Copyright (c) 2008-2024 Shunsuke Shin\n\n" +
"Permission is hereby granted, free of charge, to any person obtaining a copy\n" +
"of this software and associated documentation files (the \"Software\"), to deal\n" +
"in the Software without restriction, including without limitation the rights\n" +
"to use, copy, modify, merge, publish, distribute, sublicense, and/or sell\n" +
"copies of the Software, and to permit persons to whom the Software is\n" +
"furnished to do so, subject to the following conditions:\n\n" +
"The above copyright notice and this permission notice shall be included in\n" +
"all copies or substantial portions of the Software.\n\n" +
"THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\n" +
"IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\n" +
"FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\n" +
"AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\n" +
"LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\n" +
"OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN\n" +
"THE SOFTWARE.\n\n" +
"2. OpenCV (Open Source Computer Vision Library)\n" +
"--------------------------------------------------\n" +
"License agreement for Open Source Computer Vision Library.\n" +
"Copyright (C) 2000-2024, Intel Corporation, all rights reserved.\n" +
"Copyright (C) 2009-2011, Willow Garage Inc., all rights reserved.\n" +
"Copyright (C) 2009-2016, OpenCV Foundation, all rights reserved.\n" +
"Copyright (C) 2016-2024, Itseez Inc., all rights reserved.\n" +
"Third party copyrights are property of their respective owners.";
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}
