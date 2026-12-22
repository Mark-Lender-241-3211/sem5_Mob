using System.Text.Json;

namespace Geometry.Core;

public sealed class FigureStorage(string file)
{
    public void Load(FigureSet set)
    {
        try
        {
            var masks = JsonSerializer.Deserialize<ushort[]>(File.ReadAllText(file))
                ?? throw new JsonException();
            foreach (ushort mask in masks.Distinct())
                set.Add(new Figure(mask));
        }
        catch (FileNotFoundException) { Save([]); }
        catch (DirectoryNotFoundException) { Save([]); }
        catch (JsonException)
        {
            // Сохраняем повреждённый файл для возможного восстановления.
            File.Move(file, file + $".{Guid.NewGuid():N}.bak");
            throw;
        }
    }

    public void Save(IEnumerable<Figure> figures)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(figures.Select(f => f.Mask).Distinct()));
            File.Move(temp, file, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
