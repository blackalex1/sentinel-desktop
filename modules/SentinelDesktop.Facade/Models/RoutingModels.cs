using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SentinelDesktop.Facade;

namespace SentinelDesktop.Models;

public class TargetOption
{
    public string Value { get; set; } = "DIRECT";
    public UiTone Tone { get; set; } = UiTone.Success;

    public override bool Equals(object? obj) => obj is TargetOption other && other.Value == Value;
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value;
}

public partial class CorePreset : ObservableObject
{
    public static readonly TargetOption[] TargetOptions = new[]
    {
        new TargetOption { Value = "DIRECT", Tone = UiTone.Success },
        new TargetOption { Value = "VPN", Tone = UiTone.Accent },
        new TargetOption { Value = "BLOCK", Tone = UiTone.Danger }
    };

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("defaultTarget")]
    public string DefaultTarget { get; set; } = "direct";

    [JsonPropertyName("rulesCount")]
    public int RulesCount { get; set; } = 1;

    [JsonPropertyName("type")]
    public string Type { get; set; } = "quick_rule";

    [JsonPropertyName("domains")]
    public List<string> Domains { get; set; } = new();

    [JsonPropertyName("ips")]
    public List<string> IPs { get; set; } = new();

    [JsonPropertyName("protocols")]
    public List<string> Protocols { get; set; } = new();

    [JsonPropertyName("ports")]
    public List<string> Ports { get; set; } = new();

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetTone))]
    [NotifyPropertyChangedFor(nameof(TargetDisplayName))]
    [NotifyPropertyChangedFor(nameof(SelectedTargetOption))]
    private string _selectedTarget = "direct";

    [JsonIgnore]
    public TargetOption SelectedTargetOption
    {
        get
        {
            var norm = SelectedTarget?.ToUpperInvariant() switch
            {
                "BLOCK" or "BLOCKED" or "REJECT" => "BLOCK",
                "PROXY" or "VPN" => "VPN",
                _ => "DIRECT"
            };
            return TargetOptions.FirstOrDefault(o => o.Value == norm) ?? TargetOptions[0];
        }
        set
        {
            if (value != null)
            {
                var norm = value.Value?.ToUpperInvariant() switch
                {
                    "BLOCKED" or "BLOCK" => "block",
                    "VPN" or "PROXY" => "proxy",
                    _ => "direct"
                };
                if (SelectedTarget != norm)
                {
                    SelectedTarget = norm;
                }
            }
        }
    }

    [RelayCommand]
    public void SetTarget(string target)
    {
        if (!string.IsNullOrEmpty(target))
        {
            SelectedTarget = target.ToLowerInvariant();
        }
    }

    [JsonIgnore]
    public string TargetDisplayName => SelectedTargetOption.Value;

    [JsonIgnore]
    public UiTone TargetTone => SelectedTargetOption.Tone;

    [JsonIgnore]
    public string ConditionsSummary
    {
        get
        {
            var list = new List<string>();
            if (Domains != null && Domains.Count > 0) list.Add($"Domains: {Domains.Count} шт.");
            if (IPs != null && IPs.Count > 0) list.Add($"IP: {string.Join(", ", IPs.Take(2))}");
            if (Protocols != null && Protocols.Count > 0) list.Add($"Proto: {string.Join(", ", Protocols)}");
            if (Ports != null && Ports.Count > 0) list.Add($"Ports: {string.Join(", ", Ports)}");
            return list.Count > 0 ? string.Join(" • ", list) : "all traffic";
        }
    }
}

public partial class CustomRoutingRule : ObservableObject
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [ObservableProperty]
    [property: JsonPropertyName("name")]
    private string _name = "Новое правило";

    [ObservableProperty]
    [property: JsonPropertyName("action")]
    [NotifyPropertyChangedFor(nameof(ActionTone))]
    [NotifyPropertyChangedFor(nameof(ActionDisplayName))]
    private string _action = "direct";

    [JsonPropertyName("domains")]
    public List<string> Domains { get; set; } = new();

    [JsonPropertyName("ips")]
    public List<string> IPs { get; set; } = new();

    [JsonPropertyName("ports")]
    public List<string> Ports { get; set; } = new();

    [JsonPropertyName("protocols")]
    public List<string> Protocols { get; set; } = new();

    [ObservableProperty]
    [property: JsonPropertyName("isEnabled")]
    private bool _isEnabled = true;

    [JsonIgnore]
    public string ActionDisplayName => Action?.ToUpperInvariant() switch
    {
        "BLOCK" or "BLOCKED" => "BLOCKED",
        "PROXY" or "VPN" => "VPN",
        _ => "DIRECT"
    };

    [JsonIgnore]
    public UiTone ActionTone => Action?.ToUpperInvariant() switch
    {
        "BLOCK" or "BLOCKED" => UiTone.Danger,
        "PROXY" or "VPN" => UiTone.Accent,
        _ => UiTone.Success
    };

    [JsonIgnore]
    public string SummaryText
    {
        get
        {
            var parts = new List<string>();
            if (Domains.Count > 0) parts.Add($"Domains: {Domains.Count} шт.");
            if (IPs.Count > 0) parts.Add($"IP: {string.Join(", ", IPs.Take(2))}");
            if (Ports.Count > 0) parts.Add($"Ports: {string.Join(", ", Ports)}");
            if (Protocols.Count > 0) parts.Add($"Proto: {string.Join(", ", Protocols)}");
            return parts.Count > 0 ? string.Join(" • ", parts) : "all traffic";
        }
    }

    public void RefreshSummary()
    {
        OnPropertyChanged(nameof(SummaryText));
    }
}

public partial class RoutingTableItem : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public bool IsPreset { get; set; }
    public CorePreset? PresetRef { get; set; }
    public CustomRoutingRule? CustomRuleRef { get; set; }

    [ObservableProperty]
    private int _order;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetTone))]
    [NotifyPropertyChangedFor(nameof(TargetDisplayName))]
    private string _action = "direct";

    [ObservableProperty]
    private string _conditionsText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowOpacity))]
    [NotifyPropertyChangedFor(nameof(RowTextTone))]
    [NotifyPropertyChangedFor(nameof(ConditionsTone))]
    private bool _isEnabled = true;

    [ObservableProperty]
    private bool _isDragOver;

    [ObservableProperty]
    private bool _isDragging;

    public double RowOpacity => IsEnabled ? 1.0 : 0.45;
    public UiTone RowTextTone => IsEnabled ? UiTone.Default : UiTone.Subtle;
    public UiTone ConditionsTone => IsEnabled ? UiTone.Info : UiTone.Subtle;

    public string TargetDisplayName => Action?.ToUpperInvariant() switch
    {
        "BLOCK" or "BLOCKED" => "BLOCKED",
        "PROXY" or "VPN" => "VPN",
        _ => "DIRECT"
    };

    public UiTone TargetTone => Action?.ToUpperInvariant() switch
    {
        "BLOCK" or "BLOCKED" => UiTone.Danger,
        "PROXY" or "VPN" => UiTone.Accent,
        _ => UiTone.Success
    };
}
