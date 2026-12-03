using Microsoft.Maui.Controls.Shapes;

namespace HomeManager.Mobile.Services;

/// <summary>
/// 끌어서 순서 바꾸기 (폰·맥 공통). 줄(View)에 붙이면, 다른 줄 위로 끌어다 놓을 때 onDrop(끈 항목, 놓은 자리 항목)이 불림.
/// 맥: 마우스로 끌기 / 폰: 길게 눌러서 끌기. 실제 순서 변경·저장은 onDrop에서 ListOrder.Move + Save
/// </summary>
public static class Reorder
{
	private const string Key = "hm_reorder_item";
	private static object? _dragging;

	public static void Enable(View row, object item, Action<object, object> onDrop)
	{
		var drag = new DragGestureRecognizer { CanDrag = true };
		drag.DragStarting += (_, e) => { _dragging = item; e.Data.Properties[Key] = item; e.Data.Text = item.ToString() ?? ""; };
		drag.DropCompleted += (_, _) => _dragging = null;
		row.GestureRecognizers.Add(drag);

		var drop = new DropGestureRecognizer { AllowDrop = true };
		Shadow? oldShadow = null;
		drop.DragOver += (_, e) =>
		{
			if (_dragging == null || ReferenceEquals(_dragging, item)) return;
			e.AcceptedOperation = DataPackageOperation.Copy;
			oldShadow ??= row.Shadow;
			row.Shadow = new Shadow { Brush = Color.FromArgb("#3D63DD"), Opacity = 0.9f, Radius = 0, Offset = new Point(0, -2) };   // 놓일 자리 표시 (위쪽 파란 선)
		};
		drop.DragLeave += (_, _) => { row.Shadow = oldShadow!; oldShadow = null; };
		drop.Drop += (_, e) =>
		{
			row.Shadow = oldShadow!; oldShadow = null;
			var dragged = e.Data.Properties.TryGetValue(Key, out var v) ? v : _dragging;
			_dragging = null;
			if (dragged != null && !ReferenceEquals(dragged, item)) onDrop(dragged, item);
		};
		row.GestureRecognizers.Add(drop);
	}

	/// <summary>끌 수 있다는 표시(⋮⋮ 손잡이). 맥은 마우스를 올리면 손 모양 대신 이 표시로 알려줌</summary>
	public static Label Handle(double size = 14) => new()
	{
		Text = "⋮⋮", FontSize = size, TextColor = Color.FromArgb("#B0B8C4"), VerticalOptions = LayoutOptions.Center,
		Margin = new Thickness(0, 0, 6, 0),
	};
}
