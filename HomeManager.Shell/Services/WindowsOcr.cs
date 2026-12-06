using HomeManager.Transaction.Services;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace HomeManager.Shell.Services
{
    /// <summary>
    /// 윈도우에 들어 있는 글자 인식(Windows.Media.Ocr, 한국어)으로 영수증 사진 읽기.
    /// 작은 사진은 글자가 뭉개져서 긴 변 1800px 정도로 키워서 읽음
    /// </summary>
    public static class WindowsOcr
    {
        public static void Register()
        {
            try
            {
                var lang = new Windows.Globalization.Language("ko");
                if (!OcrEngine.IsLanguageSupported(lang) && OcrEngine.TryCreateFromUserProfileLanguages() == null) return;
                ReceiptReader.Ocr = ReadAsync;
            }
            catch (Exception ex)
            {
                HomeManager.Core.Infrastructure.Logging.AppLog.Info($"글자 인식 사용 불가: {ex.Message}");
            }
        }

        private static async Task<IReadOnlyList<OcrBox>> ReadAsync(string path)
        {
            var file = await StorageFile.GetFileFromPathAsync(System.IO.Path.GetFullPath(path));
            using var stream = await file.OpenAsync(FileAccessMode.Read);
            var dec = await BitmapDecoder.CreateAsync(stream);
            var longSide = (double)Math.Max(dec.PixelWidth, dec.PixelHeight);
            var scale = Math.Min(Math.Max(1.0, 1800.0 / longSide), OcrEngine.MaxImageDimension / longSide);
            var tr = new BitmapTransform
            {
                ScaledWidth = (uint)(dec.PixelWidth * scale),
                ScaledHeight = (uint)(dec.PixelHeight * scale),
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            using var bmp = await dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, tr,
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
            var eng = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("ko"))
                      ?? OcrEngine.TryCreateFromUserProfileLanguages()
                      ?? throw new InvalidOperationException("이 PC에 한국어 글자 인식이 없어요 (설정 → 언어에서 한국어 추가)");
            var r = await eng.RecognizeAsync(bmp);
            return r.Lines.SelectMany(l => l.Words)
                .Select(w => new OcrBox(w.Text, w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height))
                .ToList();
        }
    }
}
