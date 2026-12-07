using CoreGraphics;
using Foundation;
using HomeManager.Transaction.Services;
using ImageIO;   // CGImagePropertyOrientation
using UIKit;
using Vision;

namespace HomeManager.Mobile.Platforms.MacCatalyst;

/// <summary>
/// 맥 영수증 글자 인식: 애플 Vision (VNRecognizeTextRequest, 한국어 — macOS 13 이상).
/// 줄 단위 상자를 화면 좌표(위가 0)로 바꿔 넘기면 Shared의 ReceiptText가 같은 높이끼리 묶음.
/// ※ 윈도우에서 빌드 확인 못 함 — 맥 세션에서 빌드·확인 부탁 (HANDOFF.md)
/// </summary>
public static class VisionOcr
{
	public static void Register()
	{
		if (OperatingSystem.IsMacCatalystVersionAtLeast(16)) ReceiptReader.Ocr = ReadAsync;
	}

	private static Task<IReadOnlyList<OcrBox>> ReadAsync(string path) => Task.Run<IReadOnlyList<OcrBox>>(() =>
	{
		using var img = UIImage.FromFile(path) ?? throw new InvalidOperationException("사진을 열 수 없어요");
		var cg = img.CGImage ?? throw new InvalidOperationException("사진을 열 수 없어요");
		double w = cg.Width, h = cg.Height;
		var boxes = new List<OcrBox>();
		using var req = new VNRecognizeTextRequest((r, err) =>
		{
			foreach (var o in r.GetResults<VNRecognizedTextObservation>() ?? Array.Empty<VNRecognizedTextObservation>())
			{
				var top = o.TopCandidates(1).FirstOrDefault();
				if (top == null) continue;
				var b = o.BoundingBox; // 0~1, 아래가 0
				boxes.Add(new OcrBox(top.String, b.X * w, (1 - b.Y - b.Height) * h, b.Width * w, b.Height * h));
			}
		})
		{
			RecognitionLevel = VNRequestTextRecognitionLevel.Accurate,
			RecognitionLanguages = new[] { "ko-KR", "en-US" },
			UsesLanguageCorrection = true,
		};
		using var handler = new VNImageRequestHandler(cg, ToOrientation(img.Orientation), new NSDictionary());
		if (!handler.Perform(new VNRequest[] { req }, out var error))
			throw new InvalidOperationException(error?.LocalizedDescription ?? "글자 인식 실패");
		return boxes;
	});

	private static CGImagePropertyOrientation ToOrientation(UIImageOrientation o) => o switch
	{
		UIImageOrientation.Down => CGImagePropertyOrientation.Down,
		UIImageOrientation.Left => CGImagePropertyOrientation.Left,
		UIImageOrientation.Right => CGImagePropertyOrientation.Right,
		UIImageOrientation.UpMirrored => CGImagePropertyOrientation.UpMirrored,
		UIImageOrientation.DownMirrored => CGImagePropertyOrientation.DownMirrored,
		UIImageOrientation.LeftMirrored => CGImagePropertyOrientation.LeftMirrored,
		UIImageOrientation.RightMirrored => CGImagePropertyOrientation.RightMirrored,
		_ => CGImagePropertyOrientation.Up,
	};
}
