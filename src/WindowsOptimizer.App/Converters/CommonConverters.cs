namespace WindowsOptimizer.App.Converters;

using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WindowsOptimizer.Core.Models;

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            var invert = parameter?.ToString()?.Equals("Invert", StringComparison.OrdinalIgnoreCase) == true;
            return (b ^ invert) ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Visibility v)
        {
            var invert = parameter?.ToString()?.Equals("Invert", StringComparison.OrdinalIgnoreCase) == true;
            return (v == Visibility.Visible) ^ invert;
        }
        return false;
    }
}

public class BoolToBackgroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            return b ? Application.Current.FindResource("AccentPrimary") : Application.Current.FindResource("BackgroundTertiary");
        }
        return Application.Current.FindResource("BackgroundTertiary");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BoolToBorderConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            return b ? Application.Current.FindResource("AccentPrimary") : Application.Current.FindResource("BorderPrimary");
        }
        return Application.Current.FindResource("BorderPrimary");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ServiceStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ServiceStatus status)
        {
            return status switch
            {
                ServiceStatus.Running => Application.Current.FindResource("SuccessBrush"),
                ServiceStatus.Stopped => Application.Current.FindResource("ForegroundTertiary"),
                ServiceStatus.StartPending or ServiceStatus.StopPending or ServiceStatus.ContinuePending or ServiceStatus.PausePending => Application.Current.FindResource("WarningBrush"),
                ServiceStatus.Paused => Application.Current.FindResource("InfoBrush"),
                _ => Application.Current.FindResource("ForegroundTertiary")
            };
        }
        return Application.Current.FindResource("ForegroundTertiary");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ServiceStatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ServiceStatus status)
        {
            var running = status == ServiceStatus.Running;
            if (parameter as string == "Icon")
                return Geometry.Parse(running ? "M3,3 H13 V13 H3 Z" : "M4,2 L14,8 L4,14 Z");
            if (parameter as string == "Toggle")
                return running ? "Detener servicio" : "Iniciar servicio";

            return status switch
            {
                ServiceStatus.Running => "En ejecución",
                ServiceStatus.Stopped => "Detenido",
                ServiceStatus.StartPending => "Iniciando...",
                ServiceStatus.StopPending => "Deteniéndose...",
                ServiceStatus.Paused => "Pausado",
                ServiceStatus.PausePending => "Pausando...",
                ServiceStatus.ContinuePending => "Reanudando...",
                _ => "Desconocido"
            };
        }
        return "Desconocido";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ServiceCategoryToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ServiceOptimizationCategory category)
        {
            return category switch
            {
                ServiceOptimizationCategory.SafeToDisable => Application.Current.FindResource("CategorySafeBrush"),
                ServiceOptimizationCategory.Optional => Application.Current.FindResource("CategoryOptionalBrush"),
                ServiceOptimizationCategory.NotRecommended => Application.Current.FindResource("CategoryNotRecommendedBrush"),
                ServiceOptimizationCategory.Critical => Application.Current.FindResource("CategoryCriticalBrush"),
                _ => Application.Current.FindResource("ForegroundTertiary")
            };
        }
        return Application.Current.FindResource("ForegroundTertiary");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ServiceCategoryToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ServiceOptimizationCategory category)
        {
            if (parameter as string == "Initial")
                return category switch
                {
                    ServiceOptimizationCategory.SafeToDisable => "S",
                    ServiceOptimizationCategory.Optional => "O",
                    ServiceOptimizationCategory.NotRecommended => "N",
                    _ => "C"
                };

            return category switch
            {
                ServiceOptimizationCategory.SafeToDisable => "Seguro de desactivar",
                ServiceOptimizationCategory.Optional => "Opcional",
                ServiceOptimizationCategory.NotRecommended => "No recomendado",
                ServiceOptimizationCategory.Critical => "Crítico",
                _ => "Desconocido"
            };
        }
        return "Desconocido";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ServiceRecommendationToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ServiceRecommendation rec)
        {
            return rec switch
            {
                ServiceRecommendation.Disable => "Desactivar",
                ServiceRecommendation.SetToManual => "Establecer en Manual",
                ServiceRecommendation.KeepAsIs => "Mantener",
                ServiceRecommendation.Investigate => "Investigar",
                _ => "Desconocido"
            };
        }
        return "Desconocido";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is bool b && !b;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is bool b && !b;
    }
}

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var invert = parameter?.ToString()?.Equals("Invert", StringComparison.OrdinalIgnoreCase) == true;
        return (value == null) ^ invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BytesToDisplayConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long bytes)
        {
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            double dblBytes = bytes;
            while (dblBytes >= 1024 && i < suffixes.Length - 1)
            {
                dblBytes /= 1024;
                i++;
            }
            return $"{dblBytes:F1} {suffixes[i]}";
        }
        return "0 B";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class EnumToBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value == null || parameter == null) return false;
        return value.Equals(parameter);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value.Equals(true) ? parameter : Binding.DoNothing;
    }
}

public class MultiBoolAndConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        return values.All(v => v is bool b && b);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class MultiBoolOrConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        return values.Any(v => v is bool b && b);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class AvailabilityToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is PrivacySettingAvailability avail)
        {
            return avail switch
            {
                PrivacySettingAvailability.Available => App.Current.FindResource("SuccessFill"),
                PrivacySettingAvailability.RequiresAdmin => App.Current.FindResource("WarningFill"),
                PrivacySettingAvailability.RequiresProEdition => App.Current.FindResource("InfoFill"),
                PrivacySettingAvailability.RequiresEnterpriseEdition => App.Current.FindResource("AccentPrimary"),
                PrivacySettingAvailability.BlockedByPolicy => App.Current.FindResource("ErrorFill"),
                PrivacySettingAvailability.NotSupported => App.Current.FindResource("NeutralFill"),
                _ => App.Current.FindResource("NeutralFill")
            };
        }
        return App.Current.FindResource("NeutralFill");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class AvailabilityToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is PrivacySettingAvailability avail)
        {
            return avail == PrivacySettingAvailability.Available || avail == PrivacySettingAvailability.RequiresAdmin;
        }
        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BoolToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            if (parameter is string param && param.Contains("Success"))
            {
                return b ? App.Current.FindResource("SuccessFill") : App.Current.FindResource("NeutralFill");
            }
            return b ? App.Current.FindResource("AccentText") : App.Current.FindResource("ForegroundTertiary");
        }
        return App.Current.FindResource("ForegroundTertiary");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BoolToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            if (parameter is string param && param.Contains("/"))
            {
                var parts = param.Split('/');
                return b ? parts[0] : parts[1];
            }
            return b ? "Sí" : "No";
        }
        return "No";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BackupTypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is BackupType type)
        {
            return type switch
            {
                BackupType.Services => App.Current.FindResource("InfoFill"),
                BackupType.Privacy => App.Current.FindResource("AccentPrimary"),
                BackupType.Full => App.Current.FindResource("SuccessFill"),
                _ => App.Current.FindResource("NeutralFill")
            };
        }
        return App.Current.FindResource("NeutralFill");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class RestorePointStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is RestorePointStatus status)
        {
            return status switch
            {
                RestorePointStatus.Created => App.Current.FindResource("SuccessFill"),
                RestorePointStatus.Failed => App.Current.FindResource("ErrorFill"),
                RestorePointStatus.NotSupported => App.Current.FindResource("WarningFill"),
                RestorePointStatus.InsufficientSpace => App.Current.FindResource("ErrorFill"),
                _ => App.Current.FindResource("NeutralFill")
            };
        }
        return App.Current.FindResource("NeutralFill");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ChangeTypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ChangeType type)
        {
            return type switch
            {
                ChangeType.ServiceStartupTypeChanged => App.Current.FindResource("InfoFill"),
                ChangeType.ServiceStatusChanged => App.Current.FindResource("WarningFill"),
                ChangeType.PrivacySettingChanged => App.Current.FindResource("AccentPrimary"),
                ChangeType.RestorePointCreated => App.Current.FindResource("SuccessFill"),
                ChangeType.BackupCreated => App.Current.FindResource("InfoFill"),
                ChangeType.BackupRestored => App.Current.FindResource("SuccessFill"),
                ChangeType.AppUninstalled => App.Current.FindResource("ErrorFill"),
                _ => App.Current.FindResource("NeutralFill")
            };
        }
        return App.Current.FindResource("NeutralFill");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>Visible only when the bound count is zero (empty states).</summary>
public class EmptyCountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        // "Invert": visible when there is something
        => value is int count && (count == 0) != (parameter as string == "Invert") ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Spanish label of an enum value or history target type; unknown names come back unchanged.</summary>
public class EnumLabelConverter : IValueConverter
{
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["Full"] = "Completa",
        ["Services"] = "Servicios",
        ["Privacy"] = "Privacidad",
        ["Created"] = "Creado",
        ["Failed"] = "Fallido",
        ["NotSupported"] = "No compatible",
        ["InsufficientSpace"] = "Sin espacio",
        ["ServiceStartupTypeChanged"] = "Inicio de servicio",
        ["ServiceStatusChanged"] = "Estado de servicio",
        ["PrivacySettingChanged"] = "Privacidad",
        ["RestorePointCreated"] = "Punto creado",
        ["BackupCreated"] = "Copia creada",
        ["BackupRestored"] = "Restauración",
        ["AppUninstalled"] = "Desinstalación",
        ["ProfileApplied"] = "Perfil",
        ["ScheduledTaskRun"] = "Tarea programada",
        ["SystemTweakChanged"] = "Ajuste",
        ["User"] = "Usuario",
        ["Machine"] = "Equipo",
        ["Both"] = "Ambos",
        ["App"] = "App",
        ["Profile"] = "Perfil",
        ["Service"] = "Servicio",
        ["Backup"] = "Copia",
        ["Scheduled"] = "Programador",
        ["RestorePoint"] = "Punto",
        ["Startup"] = "Inicio",
        ["Tweak"] = "Ajuste",
        ["Guided"] = "Modo guiado",
        ["StoreApp"] = "App de la Tienda"
    };

    public static string Label(object? value) => Labels.GetValueOrDefault(value?.ToString() ?? "", value?.ToString() ?? "");

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Label(value);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
