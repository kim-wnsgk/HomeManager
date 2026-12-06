using HomeManager.Core.Infrastructure.Logging;
using HomeManager.Mobile.Pages;
using HomeManager.Mobile.ViewModels;
using HomeManager.Transaction.Services;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 영수증 사진 → 내역 추가 창 (폰·맥 공통 흐름). 사진 고르기/찍기 → 글자 인식(기기별) →
/// Shared ReceiptParser로 금액·날짜·가게·카드·분류 채움 → 사용자가 확인하고 저장
/// </summary>
public static class ReceiptFlow
{
	public static bool Available => ReceiptReader.Available;

	public static async Task StartAsync(string owner)
	{
		var path = await PickAsync();
		if (path == null) return;
		ReceiptResult r;
		try
		{
			Toast.Show("영수증 읽는 중…");
			r = await ReceiptReader.ReadAsync(path, AppState.Store.Data, owner);
		}
		catch (Exception ex)
		{
			AppLog.Error($"영수증 인식 실패: {ex.Message}");
			Toast.Show("영수증 사진을 읽지 못했어요: " + ex.Message);
			return;
		}
		AppLog.Info($"영수증 인식: {(r.Found ? "금액 찾음" : "금액 못 찾음")}");
#if DEBUG
		// 개발용: 인식한 글자 확인 (Release에는 안 들어감)
		try { File.WriteAllText(Path.Combine(FileSystem.CacheDirectory, "receipt_last.txt"), r.RawText); } catch { }
#endif
		var vm = new EntryEditorVM(r.ToEntry(owner), null, owner, isCopy: true)
		{
			TitleOverride = "영수증으로 추가",
			Notice = ReceiptReader.Notice(r, AppState.Store.Data),
		};
		await EntryPage.OpenAsync(vm);
	}

	/// <summary>폰: 찍기/앨범 고르기 · 맥: 사진 파일 고르기. 앱 캐시 폴더에 복사한 경로를 돌려줌</summary>
	private static async Task<string?> PickAsync()
	{
		try
		{
			FileResult? f;
			if (DeviceInfo.Platform == DevicePlatform.Android)
			{
				var page = Application.Current?.Windows.FirstOrDefault()?.Page;
				var how = page == null ? "앨범에서 고르기"
					: await page.DisplayActionSheet("영수증 사진", "취소", null, "카메라로 찍기", "앨범에서 고르기");
				if (how == "카메라로 찍기")
				{
					if (!MediaPicker.Default.IsCaptureSupported) { Toast.Show("이 기기에서는 카메라를 쓸 수 없어요"); return null; }
					if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted) { Toast.Show("카메라 권한이 필요해요"); return null; }
					f = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "영수증 찍기" });
				}
				else if (how == "앨범에서 고르기")
					f = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { Title = "영수증 사진 고르기" });
				else return null;
			}
			else
			{
				f = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "영수증 사진 고르기", FileTypes = FilePickerFileType.Images });
			}
			if (f == null) return null;
			// 고른 사진은 임시 위치일 수 있어서 앱 캐시로 복사 (인식 끝나면 다음번에 덮어씀)
			var dest = Path.Combine(FileSystem.CacheDirectory, "receipt" + (Path.GetExtension(f.FileName) is { Length: > 0 } e ? e : ".jpg"));
			await using (var src = await f.OpenReadAsync())
			await using (var dst = File.Create(dest))
				await src.CopyToAsync(dst);
			return dest;
		}
		catch (Exception ex)
		{
			AppLog.Error($"영수증 사진 고르기 실패: {ex.Message}");
			Toast.Show("사진을 가져오지 못했어요: " + ex.Message);
			return null;
		}
	}
}
