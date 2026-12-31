using System.Text;

namespace ZuneDeploy.XNA.Protocol;

internal class Schema {
    private readonly Dictionary<string, RemoteProcedure> _procedures = [];

    private Schema(List<RemoteProcedure> procs) {
        procs.ForEach(p => _procedures.Add(p.Name, p));
    }

    public RemoteProcedure GetDefinition(string name) {
        return _procedures[name];
    }

    public override string ToString() {
        var sb = new StringBuilder();
        foreach (var def in _procedures.Values) {
            sb.Append($"{def.Name}(");
            for (int i = 0; i < def.Parameters.Count; i++) {
                var param = def.Parameters[i];
                sb.Append($"{param.Type} {param.Name}");
                if (i != def.Parameters.Count - 1) {
                    sb.Append(", ");
                }
            }
            sb.AppendLine(")");
        }
        return sb.ToString();
    }

    public static async Task<Schema> ReadFromStreamAsync(Stream stream) {
        var reader = new AsyncBinaryReader(stream);
        await Message.ValidateHeaderAndTypeAsync(reader, MessageType.Schema);

        List<RemoteProcedure> procedures = [];

        byte procCount = await reader.ReadByteAsync();
        for (int i = 0; i < procCount; i++) {
            string procName = await reader.ReadStringAsync();
            byte paramCount = await reader.ReadByteAsync();

            List<Parameter> parameters = new(paramCount);
            for (int j = 0; j < paramCount; j++) {
                string parameterName = await reader.ReadStringAsync();
                var parameterType = (ParameterType)await reader.ReadByteAsync();
                parameters.Add(new Parameter(parameterName, parameterType));
            }

            procedures.Add(new RemoteProcedure(procName, parameters.AsReadOnly()));
        }

        return new Schema(procedures);
    }
}
