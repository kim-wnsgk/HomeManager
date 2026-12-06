using Android.Gms.Tasks;
using Android.Runtime;
using HomeManager.Transaction.Services;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Korean;

namespace HomeManager.Mobile.Platforms.Android;

/// <summary>
/// 폰 영수증 글자 인식: 구글 ML Kit 한국어 (앱 안에 모델이 들어 있어 인터넷 없이 동작).
/// 낱말(Element) 단위 상자를 넘기면 Shared의 ReceiptText가 줄로 묶고 ReceiptParser가 칸을 채움
/// </summary>
public static class MlKitOcr
{
	public static void Register() => ReceiptReader.Ocr = ReadAsync;

	private static async System.Threading.Tasks.Task<IReadOnlyList<OcrBox>> ReadAsync(string path)
	{
		var ctx = global::Android.App.Application.Context;
		// FromFilePath는 사진의 회전 정보(EXIF)를 반영해 줌
		var image = InputImage.FromFilePath(ctx, global::Android.Net.Uri.FromFile(new Java.IO.File(path)));
		var client = TextRecognition.GetClient(new KoreanTextRecognizerOptions.Builder().Build());
		try
		{
			var result = await Await(client.Process(image));
			var text = result.JavaCast<Text>();
			var boxes = new List<OcrBox>();
			foreach (var block in text.TextBlocks)
				foreach (var line in block.Lines)
					foreach (var el in line.Elements)
					{
						var r = el.BoundingBox;
						if (r == null) continue;
						boxes.Add(new OcrBox(el.Text, r.Left, r.Top, r.Width(), r.Height()));
					}
			return boxes;
		}
		finally { client.Close(); }
	}

	private static System.Threading.Tasks.Task<Java.Lang.Object> Await(global::Android.Gms.Tasks.Task task)
	{
		var tcs = new TaskCompletionSource<Java.Lang.Object>();
		var l = new Listener(tcs);
		task.AddOnSuccessListener(l);
		task.AddOnFailureListener(l);
		return tcs.Task;
	}

	private sealed class Listener : Java.Lang.Object, IOnSuccessListener, IOnFailureListener
	{
		private readonly TaskCompletionSource<Java.Lang.Object> _tcs;
		public Listener(TaskCompletionSource<Java.Lang.Object> tcs) => _tcs = tcs;
		public void OnSuccess(Java.Lang.Object? result) => _tcs.TrySetResult(result!);
		public void OnFailure(Java.Lang.Exception e) => _tcs.TrySetException(new Exception(e.Message ?? "글자 인식 실패"));
	}
}
