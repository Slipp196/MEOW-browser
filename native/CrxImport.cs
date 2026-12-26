using System.IO.Compression;

namespace Hype;

public sealed partial class BrowserForm
{
    internal async Task InstallCrxAsync(string file)
    {
        string temporary=Path.Combine(Path.GetTempPath(),"HypeCrx-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            string folder=await Task.Run(()=>{
                using var input=File.OpenRead(file);
                using var reader=new BinaryReader(input);
                if(reader.ReadUInt32()!=0x34327243) throw new IOException("Файл не является CRX.");
                uint version=reader.ReadUInt32();
                long skip=version switch
                {
                    2=>(long)reader.ReadUInt32()+reader.ReadUInt32(),
                    3=>reader.ReadUInt32(),
                    _=>throw new IOException("Версия CRX не поддерживается.")
                };
                if(skip<0 || skip>input.Length-input.Position) throw new IOException("Неверный заголовок CRX.");
                input.Position+=skip;
                string zip=Path.Combine(temporary,"extension.zip");
                using(var output=File.Create(zip)) input.CopyTo(output);
                string unpacked=Path.Combine(temporary,"unpacked");
                ZipFile.ExtractToDirectory(zip,unpacked);
                return unpacked;
            });
            await InstallExtensionAsync(folder);
        }
        finally
        {
            try { Directory.Delete(temporary,true); } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
    }
}
