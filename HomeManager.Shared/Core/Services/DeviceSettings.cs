using HomeManager.Core.Infrastructure.Logging;
using System.Text.Json;

namespace HomeManager.Core.Services
{
    /// <summary>
    /// 이 기기(PC·폰·맥)에만 해당하는 설정. 동기화하지 않음 (기기마다 쓰는 사람이 다르니까).
    /// - Me: 이 기기를 쓰는 사람(남편/아내) → 새 내역·계좌·메모의 기본 사용자, 변경 기록의 "누가"
    /// 저장 위치: 데이터 폴더의 device_settings.json
    /// </summary>
    public static class DeviceSettings
    {
        private class Data { public string Me { get; set; } = "남편"; }

        private static readonly object _lock = new();
        private static Data? _data;
        private static string FilePath => Path.Combine(DataService.DataDir, "device_settings.json");

        /// <summary>파일이 아직 없는지 (폰·맥에서 예전 설정을 옮겨올 때 씀)</summary>
        public static bool IsNew => !File.Exists(FilePath);

        public static event Action? Changed;

        /// <summary>이 기기를 쓰는 사람 (남편/아내)</summary>
        public static string Me
        {
            get { lock (_lock) return (_data ??= Load()).Me; }
            set
            {
                lock (_lock)
                {
                    _data ??= Load();
                    if (_data.Me == value) return;
                    _data.Me = value;
                    Save(_data);
                }
                AppLog.Info($"이 기기를 쓰는 사람: {value}");
                Changed?.Invoke();
            }
        }

        private static Data Load()
        {
            try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) ?? new(); }
            catch (Exception ex) { AppLog.Warn($"기기 설정 읽기 실패: {ex.Message}"); }
            return new();
        }

        private static void Save(Data d)
        {
            try
            {
                Directory.CreateDirectory(DataService.DataDir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { AppLog.Warn($"기기 설정 저장 실패: {ex.Message}"); }
        }
    }
}
