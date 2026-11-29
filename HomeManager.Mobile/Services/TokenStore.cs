using HomeManager.Core.Infrastructure.Logging;
using System.Security.Cryptography;
using System.Text;

namespace HomeManager.Mobile.Services;

/// <summary>
/// GitHub 토큰 보관.
/// 1순위: 기기 보안 저장소(폰: 안드로이드 Keystore, 맥: 키체인) → 설정 파일엔 "securestorage:v1" 표시만 남김.
/// 맥에서 애플 개발자 등록 없이 ad-hoc 서명하면 키체인 권한이 없어 막힐 수 있음 →
/// 2순위: AES-GCM으로 암호화해서 설정 파일에 "aesgcm:v1:..." 로 저장.
///   암호화 키는 데이터 폴더와 다른 곳(~/Library/Application Support/HomeManager-key/token.key, 이 사용자만 읽기)에 둬서
///   데이터 폴더를 백업·복사해도 토큰이 같이 풀리지 않게 함.
/// </summary>
public static class TokenStore
{
	private const string Key = "github_token";
	private const string SecureMark = "securestorage:v1";
	private const string AesPrefix = "aesgcm:v1:";

	public static string Protect(string token)
	{
		try
		{
			SecureStorage.Default.SetAsync(Key, token).GetAwaiter().GetResult();
			// 저장된 척하고 실제로는 안 되는 경우가 있어 다시 읽어서 확인
			if (SecureStorage.Default.GetAsync(Key).GetAwaiter().GetResult() == token) return SecureMark;
			AppLog.Warn("보안 저장소에 토큰이 저장되지 않음 → 암호화 파일 방식으로 대신");
		}
		catch (Exception ex) { AppLog.Warn($"보안 저장소(키체인) 사용 불가 → 암호화 파일 방식으로 대신: {ex.Message}"); }
		return AesPrefix + Encrypt(token);
	}

	public static string Unprotect(string stored)
	{
		if (stored == SecureMark) return SecureStorage.Default.GetAsync(Key).GetAwaiter().GetResult() ?? "";
		if (stored.StartsWith(AesPrefix)) return Decrypt(stored[AesPrefix.Length..]);
		return "";
	}

	/// <summary>로그아웃: 어느 방식으로 저장했든 지움 (암호화 파일 방식은 설정 파일의 값을 비우면 끝)</summary>
	public static void Clear()
	{
		try { SecureStorage.Default.Remove(Key); } catch { /* 키체인이 막혀 있으면 지울 것도 없음 */ }
	}

	// ── AES-GCM ──
	private static string KeyFile
	{
		get
		{
			// 테스트 등으로 데이터 폴더를 바꿨으면(HOMEMANAGER_DATA) 키도 그 옆에 둬서 실제 키를 건드리지 않음
			var test = Environment.GetEnvironmentVariable("HOMEMANAGER_DATA");
			var baseDir = !string.IsNullOrEmpty(test) ? test + "-key"
				: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "HomeManager-key");
			return Path.Combine(baseDir, "token.key");
		}
	}

	private static byte[] LoadOrCreateKey()
	{
		var path = KeyFile;
		if (File.Exists(path))
		{
			var k = File.ReadAllBytes(path);
			if (k.Length == 32) return k;
		}
		var dir = Path.GetDirectoryName(path)!;
		Directory.CreateDirectory(dir);
		var key = RandomNumberGenerator.GetBytes(32);
		File.WriteAllBytes(path, key);
		if (!OperatingSystem.IsWindows())
		{
			// 이 사용자만 읽고 쓰기 (폴더 700, 파일 600)
			File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
		return key;
	}

	private static string Encrypt(string text)
	{
		var key = LoadOrCreateKey();
		var nonce = RandomNumberGenerator.GetBytes(12);
		var plain = Encoding.UTF8.GetBytes(text);
		var cipher = new byte[plain.Length];
		var tag = new byte[16];
		using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
		return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
	}

	private static string Decrypt(string b64)
	{
		var all = Convert.FromBase64String(b64);
		if (all.Length < 28 || !File.Exists(KeyFile)) return "";
		var key = File.ReadAllBytes(KeyFile);
		var nonce = all[..12]; var tag = all[12..28]; var cipher = all[28..];
		var plain = new byte[cipher.Length];
		using (var aes = new AesGcm(key, 16)) aes.Decrypt(nonce, cipher, tag, plain);
		return Encoding.UTF8.GetString(plain);
	}
}
