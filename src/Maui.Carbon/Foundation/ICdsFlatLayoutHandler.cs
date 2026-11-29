namespace Maui.Carbon;

/// <summary>
/// The handler of a layout nested in a flat chrome (see <see cref="CdsControl.CanBeFlatNested"/>): it measures and
/// arranges the layout as a layout handler would, with no native view; the control's view hosts the layout's children.
/// </summary>
internal interface ICdsFlatLayoutHandler : IViewHandler;
