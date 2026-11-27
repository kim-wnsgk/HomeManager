using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HomeManager.Transaction.Models;
using System.Windows;

namespace HomeManager.Transaction.ViewModels
{
    // ═════════════════════════════════════════════════════════════════
    //  차량 등록/수정
    // ═════════════════════════════════════════════════════════════════
    public partial class VehicleEditorViewModel : EditorBase
    {
        private readonly VehicleInfo? _original;
        public bool IsEdit => _original != null;
        public string Title => IsEdit ? "차량 수정" : "차량 등록";
        public string[] FuelTypeList => Defaults.FuelTypes;

        [ObservableProperty] private string _name = "";
        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _plate = "";
        [ObservableProperty] private string _fuelType = "휘발유";
        [ObservableProperty] private string _odometerText = "";
        [ObservableProperty] private string _officialText = "";
        [ObservableProperty] private string _defaultPriceText = "";
        [ObservableProperty] private bool _commuteEnabled;
        [ObservableProperty] private string _commuteKmText = "";
        [ObservableProperty] private string _commuteOwner = "";
        [ObservableProperty] private DateTime _commuteStart = DateTime.Today;
        public string CommutePreview
        {
            get
            {
                var km = Money.Parse(CommuteKmText) ?? 0;
                if (!CommuteEnabled || km <= 0) return "";
                var eff = Money.Parse(OfficialText) ?? 0;
                var p = _original == null ? null : CarCalc.PriceAt(Data, _original.Id, DateTime.Today);
                var price = p?.price ?? (Money.Parse(DefaultPriceText) ?? 0);
                var s = $"평일마다 왕복 {km * 2:0.#}km 자동 기록 (주말·공휴일 제외)";
                if (eff > 0 && price > 0) s += $" · 하루 기름값 약 {Math.Round(km * 2 / eff * price / 10m) * 10m:N0}원";
                return s;
            }
        }
        partial void OnCommuteEnabledChanged(bool value) => OnPropertyChanged(nameof(CommutePreview));
        partial void OnCommuteKmTextChanged(string value) => OnPropertyChanged(nameof(CommutePreview));
        partial void OnOfficialTextChanged(string value) => OnPropertyChanged(nameof(CommutePreview));
        partial void OnDefaultPriceTextChanged(string value) => OnPropertyChanged(nameof(CommutePreview));
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private bool _isSold;

        public VehicleEditorViewModel(VehicleInfo? v, string owner)
        {
            _original = v;
            _owner = owner == Owners.All ? Owners.Joint : owner;
            if (v == null) return;
            _name = v.Name; _owner = v.Owner; _plate = v.Plate; _fuelType = v.FuelType;
            _odometerText = v.InitialOdometer == 0 ? "" : v.InitialOdometer.ToString("N0");
            _officialText = v.OfficialEfficiency == 0 ? "" : v.OfficialEfficiency.ToString("0.#");
            _defaultPriceText = Money.Format(v.DefaultFuelPrice);
            _commuteEnabled = v.CommuteEnabled; _commuteKmText = v.CommuteOneWayKm == 0 ? "" : v.CommuteOneWayKm.ToString("0.#");
            _commuteOwner = string.IsNullOrEmpty(v.CommuteOwner) ? v.Owner : v.CommuteOwner;
            _commuteStart = v.CommuteLastDate?.AddDays(1) ?? DateTime.Today;
            if (_commuteStart > DateTime.Today) _commuteStart = DateTime.Today;
            _memo = v.Memo; _isSold = v.IsSold;
        }

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrWhiteSpace(Name)) { Error = "차 이름을 입력해 주세요 (예: 아반떼)."; return; }
            var v = _original ?? new VehicleInfo();
            v.Name = Name.Trim(); v.Owner = Owner; v.Plate = Plate.Trim(); v.FuelType = FuelType;
            v.InitialOdometer = (int)(Money.Parse(OdometerText) ?? 0);
            v.OfficialEfficiency = Money.Parse(OfficialText) ?? 0;
            v.DefaultFuelPrice = Money.Parse(DefaultPriceText) ?? 0;
            var km = Money.Parse(CommuteKmText) ?? 0;
            if (CommuteEnabled && km <= 0) { Error = "회사까지 거리(편도 km)를 넣어주세요."; return; }
            bool turningOn = CommuteEnabled && !v.CommuteEnabled;
            v.CommuteEnabled = CommuteEnabled; v.CommuteOneWayKm = km;
            v.CommuteOwner = string.IsNullOrEmpty(CommuteOwner) ? Owner : CommuteOwner;
            // 새로 켰거나 시작일을 앞당기면 그 날부터 생성 (이미 있는 날은 건너뜀)
            if (turningOn || (CommuteEnabled && (v.CommuteLastDate == null || CommuteStart.Date <= v.CommuteLastDate.Value.Date)))
                v.CommuteLastDate = CommuteStart.Date.AddDays(-1);
            v.Memo = Memo.Trim(); v.IsSold = IsSold;
            if (_original == null) Data.Vehicles.Add(v);
            Store.Save($"차량 {(IsEdit ? "수정" : "등록")}: {v.Name}");
            Store.ProcessCommutes();
            Close(true);
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            int n = Data.FuelLogs.Count(f => f.VehicleId == _original.Id) + Data.Trips.Count(t => t.VehicleId == _original.Id)
                  + Data.Maintenances.Count(m => m.VehicleId == _original.Id);
            var msg = n > 0 ? $"이 차량의 기록이 {n}건 있습니다. 차량과 기록을 모두 삭제할까요?\n(가계부 지출 내역은 남습니다)\n\n팔았다면 '처분함' 체크를 추천해요."
                            : "이 차량을 삭제할까요?";
            if (MessageBox.Show(msg, "삭제 확인", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Data.FuelLogs.RemoveAll(f => f.VehicleId == _original.Id);
            Data.Trips.RemoveAll(t => t.VehicleId == _original.Id);
            Data.Maintenances.RemoveAll(m => m.VehicleId == _original.Id);
            Data.Vehicles.Remove(_original);
            Store.Save($"차량 삭제: {_original.Name}");
            Close(true);
        }
    }

    // ═════════════════════════════════════════════════════════════════
    //  주유 / 운행 / 정비 기록 입력
    // ═════════════════════════════════════════════════════════════════
    public partial class CarRecordEditorViewModel : EditorBase
    {
        public CarRecordKind Kind { get; }
        private readonly object? _original;
        public bool IsEdit => _original != null;
        public bool IsFuel  => Kind == CarRecordKind.Fuel;
        public bool IsTrip  => Kind == CarRecordKind.Trip;
        public bool IsMaint => Kind == CarRecordKind.Maintenance;
        public string Title => (Kind switch { CarRecordKind.Fuel => "주유 기록", CarRecordKind.Trip => "운행 기록", _ => "정비 기록" })
                               + (IsEdit ? " 수정" : " 추가");

        public List<Option> VehicleList => Data.Vehicles.Where(v => !v.IsSold || v.Id == VehicleId).Select(v => Option.Of(v)).ToList();
        public string[] FuelTypeList => Defaults.FuelTypes;
        public List<string> PurposeList => Data.TripPurposes;
        public string[] MaintItemList => Defaults.MaintenanceItems;
        public string[] MethodList => PayMethods.List;
        public List<string> RecentPlaces => Data.Trips.SelectMany(t => new[] { t.From, t.To })
            .Concat(Data.FuelLogs.Select(f => f.Station)).Where(s => !string.IsNullOrWhiteSpace(s))
            .GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(40).ToList();
        public List<string> RecentShops => Data.Maintenances.Select(m => m.Shop).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();

        [ObservableProperty] private string _vehicleId = "";
        [ObservableProperty] private DateTime _date = DateTime.Today;
        [ObservableProperty] private string _owner;
        [ObservableProperty] private string _memo = "";
        [ObservableProperty] private string _odometerText = "";

        // 주유
        [ObservableProperty] private string _fuelType = "휘발유";
        [ObservableProperty] private string _litersText = "";
        [ObservableProperty] private string _unitPriceText = "";
        [ObservableProperty] private string _amountText = "";
        [ObservableProperty] private bool _isFull = true;
        [ObservableProperty] private string _station = "";

        // 운행
        [ObservableProperty] private string _purpose = "출퇴근";
        [ObservableProperty] private string _from = "";
        [ObservableProperty] private string _to = "";
        [ObservableProperty] private string _startOdoText = "";
        [ObservableProperty] private string _endOdoText = "";
        [ObservableProperty] private string _distanceText = "";
        [ObservableProperty] private string _tollText = "";
        [ObservableProperty] private string _parkingText = "";

        // 정비
        [ObservableProperty] private string _item = "엔진오일";
        [ObservableProperty] private string _shop = "";
        [ObservableProperty] private string _nextOdoText = "";
        [ObservableProperty] private DateTime? _nextDate;

        // 결제 → 가계부 연결
        [ObservableProperty] private bool _linkToLedger = true;
        [ObservableProperty] private string _method = PayMethods.Credit;
        [ObservableProperty] private string _cardId = "";
        [ObservableProperty] private string _accountId = "";

        public List<Option> Cards => Data.Cards.Where(c => !c.IsClosed && c.Kind == Method)
            .OrderByDescending(c => c.Owner == Owner).Select(c => Option.Of(c)).ToList();
        public List<Option> Accounts => new[] { new Option("", "(선택 안 함)") }.Concat(Data.Accounts.Where(a => !a.IsClosed)
            .OrderByDescending(a => a.Owner == Owner).Select(a => Option.Of(a))).ToList();
        public bool ShowCard => PayMethods.IsCard(Method);
        public bool ShowAccount => !ShowCard;
        public bool HasCost => IsFuel || IsMaint || (Money.Parse(TollText) ?? 0) + (Money.Parse(ParkingText) ?? 0) > 0;
        public string OdoHint
        {
            get
            {
                var cur = CarViewModel.CurrentOdometer(Data, VehicleId);
                return cur > 0 ? $"지난 기록 기준 {cur:N0} km" : "계기판(누적 주행거리) 숫자";
            }
        }
        public string FuelUnit => FuelType == "전기" ? "kWh" : "L";

        public CarRecordEditorViewModel(CarRecordKind kind, object? log, string vehicleId, string owner)
        {
            Kind = kind;
            _original = log;
            _owner = owner == Owners.All ? EntryEditorViewModel.LastOwner : owner;
            _vehicleId = string.IsNullOrEmpty(vehicleId) ? Data.Vehicles.FirstOrDefault()?.Id ?? "" : vehicleId;
            var veh = Data.Vehicles.FirstOrDefault(v => v.Id == _vehicleId);
            _fuelType = veh?.FuelType ?? "휘발유";

            // 마지막 주유 결제수단/단가를 기본값으로
            var lastFuel = Data.FuelLogs.Where(f => f.VehicleId == _vehicleId).OrderByDescending(f => f.Date).FirstOrDefault();
            if (lastFuel != null && kind == CarRecordKind.Fuel)
            {
                _unitPriceText = lastFuel.UnitPrice.ToString("N0");
                _station = lastFuel.Station;
                var le = Data.Entries.FirstOrDefault(e => e.Id == lastFuel.EntryId);
                if (le != null) { _method = le.Method; _cardId = le.CardId; _accountId = le.AccountId; }
            }
            if (kind == CarRecordKind.Trip)
            {
            }
            if (string.IsNullOrEmpty(_cardId)) _cardId = Cards.FirstOrDefault()?.Id ?? "";

            switch (log)
            {
                case FuelLog f:
                    _vehicleId = f.VehicleId; _date = f.Date; _owner = f.Owner; _memo = f.Memo;
                    _odometerText = f.Odometer == 0 ? "" : f.Odometer.ToString("N0");
                    _fuelType = f.FuelType; _litersText = f.Liters.ToString("0.##"); _unitPriceText = f.UnitPrice.ToString("N0");
                    _amountText = f.Amount.ToString("N0"); _isFull = f.IsFull; _station = f.Station;
                    LoadPayment(f.EntryId); break;
                case TripLog t:
                    _vehicleId = t.VehicleId; _date = t.Date; _owner = t.Owner; _memo = t.Memo; _purpose = t.Purpose;
                    _from = t.From; _to = t.To;
                    _startOdoText = t.StartOdometer == 0 ? "" : t.StartOdometer.ToString("N0");
                    _endOdoText = t.EndOdometer == 0 ? "" : t.EndOdometer.ToString("N0");
                    _distanceText = t.Distance.ToString("0.#"); _tollText = Money.Format(t.Toll); _parkingText = Money.Format(t.Parking);
                    LoadPayment(t.EntryId); break;
                case MaintenanceLog m:
                    _vehicleId = m.VehicleId; _date = m.Date; _owner = m.Owner; _memo = m.Memo;
                    _odometerText = m.Odometer == 0 ? "" : m.Odometer.ToString("N0");
                    _item = m.Item; _shop = m.Shop; _amountText = m.Amount.ToString("N0");
                    _nextOdoText = m.NextOdometer == 0 ? "" : m.NextOdometer.ToString("N0"); _nextDate = m.NextDate;
                    LoadPayment(m.EntryId); break;
            }
        }

        private void LoadPayment(string entryId)
        {
            var e = Data.Entries.FirstOrDefault(x => x.Id == entryId);
            _linkToLedger = e != null || string.IsNullOrEmpty(entryId);
            if (e == null) return;
            _method = e.Method; _cardId = e.CardId; _accountId = e.AccountId;
        }

        // ── 주유: 금액/단가/리터 중 두 개를 넣으면 나머지 자동 계산 ──
        private readonly List<string> _edited = new();
        private bool _calc;
        private void Touch(string field)
        {
            if (_calc) return;
            _edited.Remove(field); _edited.Add(field);
            var l = Money.Parse(LitersText); var u = Money.Parse(UnitPriceText); var a = Money.Parse(AmountText);
            var target = new[] { "L", "U", "A" }.FirstOrDefault(x => !_edited.TakeLast(2).Contains(x));
            _calc = true;
            try
            {
                if (target == "L" && u > 0 && a > 0) LitersText = Math.Round(a.Value / u.Value, 2).ToString("0.##");
                else if (target == "A" && l > 0 && u > 0) AmountText = Math.Round(l.Value * u.Value, 0).ToString("N0");
                else if (target == "U" && l > 0 && a > 0) UnitPriceText = Math.Round(a.Value / l.Value, 0).ToString("N0");
            }
            finally { _calc = false; }
        }
        partial void OnLitersTextChanged(string value) => Touch("L");
        partial void OnUnitPriceTextChanged(string value) => Touch("U");
        partial void OnAmountTextChanged(string value) => Touch("A");
        partial void OnFuelTypeChanged(string value) => OnPropertyChanged(nameof(FuelUnit));

        partial void OnStartOdoTextChanged(string value) => CalcDistance();
        partial void OnEndOdoTextChanged(string value) => CalcDistance();
        private void CalcDistance()
        {
            var s = Money.Parse(StartOdoText); var e = Money.Parse(EndOdoText);
            if (s > 0 && e > s) DistanceText = (e.Value - s.Value).ToString("0.#");
        }
        partial void OnTollTextChanged(string value) => OnPropertyChanged(nameof(HasCost));
        partial void OnParkingTextChanged(string value) => OnPropertyChanged(nameof(HasCost));
        partial void OnMethodChanged(string value)
        {
            OnPropertyChanged(nameof(Cards)); OnPropertyChanged(nameof(ShowCard)); OnPropertyChanged(nameof(ShowAccount));
            if (ShowCard && !Cards.Any(c => c.Id == CardId)) CardId = Cards.FirstOrDefault()?.Id ?? "";
        }
        partial void OnOwnerChanged(string value) { OnPropertyChanged(nameof(Cards)); OnPropertyChanged(nameof(Accounts)); }
        partial void OnVehicleIdChanged(string value) { OnPropertyChanged(nameof(OdoHint)); OnPropertyChanged(nameof(EstimateText)); }
        partial void OnDistanceTextChanged(string value) => OnPropertyChanged(nameof(EstimateText));
        partial void OnDateChanged(DateTime value) => OnPropertyChanged(nameof(EstimateText));
        public string EstimateText => IsTrip ? CarCalc.EstimateText(Data, VehicleId, Money.Parse(DistanceText) ?? 0, Date) : "";
        partial void OnItemChanged(string value) => SuggestNext();

        [RelayCommand] private void SuggestNext()
        {
            var odo = (int)(Money.Parse(OdometerText) ?? 0);
            (int km, int months) = Item switch
            {
                "엔진오일" => (10000, 12), "에어컨필터" => (15000, 12), "에어필터" => (15000, 12),
                "와이퍼" => (0, 12), "타이어" => (50000, 48), "브레이크" => (40000, 0), "배터리" => (0, 48),
                "냉각수/부동액" => (40000, 24), "미션오일" => (50000, 0), "정기검사" => (0, 24),
                "자동차보험" => (0, 12), _ => (0, 0)
            };
            if (km > 0 && odo > 0) NextOdoText = (odo + km).ToString("N0");
            if (months > 0) NextDate = Date.AddMonths(months);
        }

        [RelayCommand] private void SetDate(string? s) =>
            Date = s switch { "어제" => DateTime.Today.AddDays(-1), "그제" => DateTime.Today.AddDays(-2), _ => DateTime.Today };

        [RelayCommand] private void Save()
        {
            if (string.IsNullOrEmpty(VehicleId)) { Error = "차량을 선택해 주세요."; return; }
            var odo = (int)(Money.Parse(OdometerText) ?? 0);
            var vName = Data.Vehicles.FirstOrDefault(v => v.Id == VehicleId)?.Name ?? "차량";
            decimal cost; string category, desc;
            string entryId;

            if (IsFuel)
            {
                var amount = Money.Parse(AmountText) ?? 0; var liters = Money.Parse(LitersText) ?? 0; var unit = Money.Parse(UnitPriceText) ?? 0;
                if (amount <= 0) { Error = "결제 금액을 입력해 주세요."; return; }
                var f = _original as FuelLog ?? new FuelLog();
                f.VehicleId = VehicleId; f.Date = Date.Date; f.Owner = Owner; f.Odometer = odo; f.Liters = liters;
                f.UnitPrice = unit > 0 ? unit : (liters > 0 ? Math.Round(amount / liters, 0) : 0);
                f.Amount = amount; f.IsFull = IsFull; f.FuelType = FuelType; f.Station = Station.Trim(); f.Memo = Memo.Trim();
                cost = amount; category = "주유비";
                desc = $"{vName} 주유" + (f.Station != "" ? $" · {f.Station}" : "") + (liters > 0 ? $" ({liters:0.#}{FuelUnit})" : "");
                if (_original == null) Data.FuelLogs.Add(f);
                f.EntryId = SyncEntry(f.EntryId, cost, category, desc);
                entryId = f.EntryId;
            }
            else if (IsTrip)
            {
                var dist = Money.Parse(DistanceText) ?? 0;
                if (dist <= 0) { Error = "이동 거리(km)를 입력해 주세요."; return; }
                var t = _original as TripLog ?? new TripLog();
                t.VehicleId = VehicleId; t.Date = Date.Date; t.Owner = Owner; t.Purpose = string.IsNullOrWhiteSpace(Purpose) ? "기타" : Purpose.Trim();
                t.From = From.Trim(); t.To = To.Trim();
                t.StartOdometer = (int)(Money.Parse(StartOdoText) ?? 0); t.EndOdometer = (int)(Money.Parse(EndOdoText) ?? 0);
                if (t.EndOdometer == 0 && t.StartOdometer > 0) t.EndOdometer = t.StartOdometer + (int)Math.Round(dist);
                t.Distance = dist; t.Toll = Money.Parse(TollText) ?? 0; t.Parking = Money.Parse(ParkingText) ?? 0; t.Memo = Memo.Trim();
                if (!Data.TripPurposes.Contains(t.Purpose)) Data.TripPurposes.Add(t.Purpose);
                cost = t.Toll + t.Parking; category = "주차/통행료";
                desc = $"{vName} {t.Purpose}" + (t.To != "" ? $" ({t.To})" : "") + " 하이패스/주차";
                if (_original == null) Data.Trips.Add(t);
                t.EntryId = SyncEntry(t.EntryId, cost, category, desc);
                entryId = t.EntryId;
            }
            else
            {
                var amount = Money.Parse(AmountText) ?? 0;
                if (string.IsNullOrWhiteSpace(Item)) { Error = "정비 항목을 입력해 주세요."; return; }
                var m = _original as MaintenanceLog ?? new MaintenanceLog();
                m.VehicleId = VehicleId; m.Date = Date.Date; m.Owner = Owner; m.Odometer = odo; m.Item = Item.Trim();
                m.Shop = Shop.Trim(); m.Amount = amount; m.NextOdometer = (int)(Money.Parse(NextOdoText) ?? 0); m.NextDate = NextDate;
                m.Memo = Memo.Trim();
                cost = amount;
                category = m.Item is "자동차보험" or "자동차세" ? "자동차보험/세금" : "차량정비";
                desc = $"{vName} {m.Item}" + (m.Shop != "" ? $" · {m.Shop}" : "");
                if (_original == null) Data.Maintenances.Add(m);
                m.EntryId = SyncEntry(m.EntryId, cost, category, desc);
                entryId = m.EntryId;
            }

            EntryEditorViewModel.LastOwner = Owner;
            Store.Save($"{Title.Replace(" 추가", "").Replace(" 수정", "")} {(IsEdit ? "수정" : "추가")}");
            Close(true);
        }

        /// <summary>비용을 가계부 지출로 등록/갱신/삭제하고 연결 ID 반환</summary>
        private string SyncEntry(string entryId, decimal cost, string category, string desc)
        {
            var e = Data.Entries.FirstOrDefault(x => x.Id == entryId);
            if (!LinkToLedger || cost <= 0)
            {
                if (e != null) Data.Entries.Remove(e);
                return "";
            }
            if (e == null) { e = new LedgerEntry(); Data.Entries.Add(e); }
            e.Type = EntryTypes.Expense; e.Date = Date.Date; e.Owner = Owner; e.Amount = cost; e.Category = category;
            e.Description = desc; e.Method = Method; e.Memo = Memo.Trim();
            e.CardId = ShowCard ? CardId : "";
            e.AccountId = ShowCard ? (Method == PayMethods.Check ? Store.FindCard(CardId)?.LinkedAccountId ?? "" : "") : AccountId;
            return e.Id;
        }

        [RelayCommand] private void Delete()
        {
            if (_original == null) return;
            if (MessageBox.Show("이 기록을 삭제할까요?\n(연결된 가계부 지출도 함께 삭제됩니다)", "삭제 확인",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            string entryId = "";
            switch (_original)
            {
                case FuelLog f: entryId = f.EntryId; Data.FuelLogs.Remove(f); break;
                case TripLog t: entryId = t.EntryId; Data.Trips.Remove(t); break;
                case MaintenanceLog m: entryId = m.EntryId; Data.Maintenances.Remove(m); break;
            }
            Data.Entries.RemoveAll(e => e.Id == entryId && entryId != "");
            Store.Save("자동차 기록 삭제");
            Close(true);
        }
    }
}
