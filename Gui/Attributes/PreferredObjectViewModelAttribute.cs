using System;

namespace Gui.Attributes;

/// <summary>
/// Marks the view model that should be used for an object type when more than one candidate exists.
/// This allows a replacement view model to be introduced alongside the original one (for example
/// <c>VehicleViewModel2</c> next to <c>VehicleViewModel</c>) without having to delete the original first.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PreferredObjectViewModelAttribute : Attribute;
