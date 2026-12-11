using Tomlyn.Model;
namespace Editor.App;
internal static class TaskDefaults
{
    internal static TomlTable Create(string kind) => kind switch
    {
        "level" => new TomlTable { ["sx"] = 4L, ["sz"] = 4L, ["yaw_deg"] = 0L, ["height"] = 30L, ["tolerance"] = 0.15d, ["share"] = 0.95d },
        "reach" => new TomlTable { ["machine"] = "dozer", ["radius"] = 8L },
        "fill" => new TomlTable { ["sx"] = 4L, ["sz"] = 4L, ["yaw_deg"] = 0L, ["material"] = "sand", ["tonnes"] = 10L },
        "find" => new TomlTable { ["machine"] = "large_loader" },
        "rock" => new TomlTable { ["sx"] = 6L, ["sz"] = 6L, ["yaw_deg"] = 0L, ["half_min"] = 1L, ["count"] = 1L },
        "clear" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["stones"] = true, ["half_min"] = 0.15d },
        "stones" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["half_min"] = 0.15d },
        "strip" => new TomlTable { ["sx"] = 16L, ["sz"] = 16L, ["yaw_deg"] = 0L, ["material"] = "topsoil", ["tolerance"] = 0.05d, ["share"] = 0.95d },
        "island" => new TomlTable { ["radius"] = 60L, ["depth"] = 0.1d },
        "sold" => new TomlTable { ["material"] = "gravel", ["tonnes"] = 10L },
        "crush" => new TomlTable { ["material"] = "gravel", ["tonnes"] = 10L },
        "blast" => new TomlTable { ["material"] = "rock", ["count"] = 1L },
        "track" => new TomlTable { ["length"] = 200L },
        "laps" => new TomlTable { ["length"] = 200L, ["count"] = 3L },
        "drop" => new TomlTable { ["height"] = 30L },
        "todo" => new TomlTable {  },
        "pile" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["material"] = "gravel", ["height"] = 2L, ["to"] = 10L, ["step"] = 1L, ["share"] = 0.75d, ["spoiled"] = 0.25d },
        "blown" => new TomlTable { ["sx"] = 8L, ["sz"] = 8L, ["yaw_deg"] = 0L, ["material"] = "rock", ["height"] = 30L, ["share"] = 0.9d },
        "gap" => new TomlTable { ["machine"] = "large_loader", ["sx"] = 12L, ["sz"] = 12L, ["yaw_deg"] = 0L },
        "drain" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["depth"] = 0.1d, ["share"] = 0.9d },
        "rescue" => new TomlTable { ["machine"] = "dozer", ["sx"] = 30L, ["sz"] = 30L, ["yaw_deg"] = 0L },
        "cover" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["material"] = "sand", ["depth"] = 0.5d, ["share"] = 1L },
        "scrub" => new TomlTable { ["sx"] = 20L, ["sz"] = 20L, ["yaw_deg"] = 0L, ["share"] = 0.95d },
        _ => new TomlTable()
    };
}
