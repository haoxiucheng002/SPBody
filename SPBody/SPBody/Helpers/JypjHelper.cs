using static SPBody.Helpers.EntityClass;

namespace SPBody.Helpers
{
    public class JypjHelper
    {
        public static void Encrypt(List<ResponseResult> accountLines, string jypjKey, CancellationToken cancellationToken = default)
        {
            Parallel.ForEach(accountLines, row =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(row.Khbz) ||
                    string.IsNullOrEmpty(row.Khdm) ||
                    string.IsNullOrEmpty(row.Jymm) ||
                    string.IsNullOrEmpty(row.Ticket))
                    return;
                row.Jypj = Protobuf.ProtobufSm4Base64(jypjKey, row.Khbz, row.Khdm, row.Jymm, "86400", row.Ticket)[1];
            });
        }
    }
}
