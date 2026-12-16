using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Folder for reminders.json, shopping-list.json and meter-history.json. The install script points it at C:\ProgramData\HomeDashboard.</summary>
    [Required]
    public string DataDirectory { get; set; } = "data";
}
