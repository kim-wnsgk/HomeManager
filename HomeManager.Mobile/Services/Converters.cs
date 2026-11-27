using System.Globalization;

namespace HomeManager.Mobile.Services;

/// <summary>0(또는 빈 값)이면 true — "아직 없어요" 안내 보이기용</summary>
public class IsZeroConverter : IValueConverter
{
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
	{
		null => true,
		int i => i == 0,
		string s => string.IsNullOrWhiteSpace(s),
		bool b => !b,
		_ => false
	};
	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>값이 있으면 true (문자열이 비어있지 않음, 숫자가 0이 아님)</summary>
public class HasValueConverter : IValueConverter
{
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
	{
		null => false,
		int i => i != 0,
		string s => !string.IsNullOrWhiteSpace(s),
		bool b => b,
		_ => true
	};
	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>bool 뒤집기</summary>
public class NotConverter : IValueConverter
{
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
