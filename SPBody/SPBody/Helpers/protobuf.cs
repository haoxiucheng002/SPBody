using Google.Protobuf;

namespace SPBody.Helpers
{
    public class Protobuf
    {
        public static string[] ProtobufSm4Base64(string key, string khbz, string jymm, string duration, string tyrzpj)
        {
            string[] result = new string[2];
            Session ses = new()
            {
                khbz = khbz,
                jymm = jymm
            };
            string now = DateTime.Now.ToString();
            Google.Protobuf.WellKnownTypes.Timestamp t = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime());
            ses.qssjc = t;
            Google.Protobuf.WellKnownTypes.Duration d = new()
            {
                Seconds = int.Parse(duration)
            };
            ses.yxsj = d;

            if (tyrzpj != "")
            {
                session_tyrz ses_tyrz = new()
                {
                    tyrzpj = tyrzpj
                };

                Google.Protobuf.WellKnownTypes.Timestamp s;
                s = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime().AddSeconds(Convert.ToInt32(duration)));
                ses_tyrz.sxsjc = s;
                ses.tyrz = ses_tyrz;
            }

            result[0] = ses.ToString();
            byte[] data = new byte[ses.CalculateSize()];
            using (CodedOutputStream cos = new(data))
            {
                ses.WriteTo(cos);
            }
            result[1] = SM4UTIL.Encrypt_ECB(data, key);
            return result;
        }
        public static string[] ProtobufSm4Base64(string key, string khbz, string khdm, string jymm, string duration, string tyrzpj)
        {
            string[] result = new string[2];
            session2 ses = new()
            {
                Khbz = khbz,
                Khdm = khdm,
                Jymm = jymm
            };
            string now = DateTime.Now.ToString();
            Google.Protobuf.WellKnownTypes.Timestamp t = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime());
            ses.Qssjc = t;
            Google.Protobuf.WellKnownTypes.Duration d = new()
            {
                Seconds = int.Parse(duration)
            };
            ses.Yxsj = d;

            if (tyrzpj != "")
            {
                session_tyrz2 ses_tyrz = new()
                {
                    Tyrzpj = tyrzpj
                };
                Google.Protobuf.WellKnownTypes.Timestamp s;
                s = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime().AddSeconds(Convert.ToInt32(duration)));
                ses_tyrz.Sxsjc = s;
                ses.Tyrz = ses_tyrz;
            }

            result[0] = ses.ToString();
            byte[] data = new byte[ses.CalculateSize()];
            using (CodedOutputStream cos = new(data))
            {
                ses.WriteTo(cos);
            }
            result[1] = SM4UTIL.Encrypt_ECB(data, key);
            return result;
        }
        public static string[] Base64Sm4Protobuf(string key, string jypj)
        {
            string[] result = new string[7];
            byte[] data = Decode(SM4UTIL.Decrypt_ECB2(jypj, key));
            Session ses = Session.Parser.ParseFrom(data);
            result[0] = ses.khbz;
            result[1] = ses.jymm;
            result[2] = ses.qssjc.ToString();
            result[3] = ses.yxsj.ToString().Replace("\"", "").Replace("s", "");
            result[4] = ses.tyrz.tyrzpj;
            result[5] = ses.tyrz.sxsjc.ToString();
            result[6] = ses.ToString();
            return result;
        }

        private static byte[] Decode(byte[] packet)
        {
            var i = packet.Length - 1;
            while (packet[i] == 0)
            {
                --i;
            }
            var temp = new byte[i + 1];
            Array.Copy(packet, temp, i + 1);
            return temp;
        }
    }

    /*
    public static string[] ProtobufSm4Base64(string key, string khbz, string jymm, string duration, string tyrzpj)
    {
        string[] result = new string[2];
        Session ses = new Session();
        ses.khbz = khbz;
        ses.jymm = jymm;
        string now = DateTime.Now.ToString();
        //string now = "2021-05-31T03:29:29Z";
        Google.Protobuf.WellKnownTypes.Timestamp t = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime());
        ses.qssjc = t;
        Google.Protobuf.WellKnownTypes.Duration d = new Google.Protobuf.WellKnownTypes.Duration();
        d.Seconds = int.Parse(duration);
        ses.yxsj = d;

        if (tyrzpj != "")
        {
            session_tyrz ses_tyrz = new session_tyrz();
            ses_tyrz.tyrzpj = tyrzpj;

            //Google.Protobuf.WellKnownTypes.Timestamp s = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime().AddSeconds(Convert.ToInt32(duration)));
            //使Ticket有效时间不依赖duration。若Form11.tyrz_sxsjc为空，则取duration时间
            Google.Protobuf.WellKnownTypes.Timestamp s;


            //if (Form1.isExpiredTicket)//ticket过期开启
            //{
            //    s = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime().AddSeconds(Convert.ToInt32("-" + duration)));
            //}
            //else
            //{
            s = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(Convert.ToDateTime(now).ToUniversalTime().AddSeconds(Convert.ToInt32(duration)));
            //}
            ses_tyrz.sxsjc = s;
            ses.tyrz = ses_tyrz;
        }

        result[0] = ses.ToString();
        byte[] data = new byte[ses.CalculateSize()];
        using (CodedOutputStream cos = new CodedOutputStream(data))
        {
            ses.WriteTo(cos);
        }
        result[1] = SM4UTIL.Encrypt_ECB(data, key);
        //Console.WriteLine(result);
        return result;
    }

    public static string[] base64Sm4Protobuf(string key, string jypj)
    {
        string[] result = new string[7];
        byte[] data = Decode(SM4UTIL.Decrypt_ECB2(jypj, key));
        Session ses = Session.Parser.ParseFrom(data);
        result[0] = ses.khbz;
        result[1] = ses.jymm;
        result[2] = ses.qssjc.ToString();
        result[3] = ses.yxsj.ToString().Replace("\"", "").Replace("s", "");
        result[4] = ses.tyrz.tyrzpj;
        result[5] = ses.tyrz.sxsjc.ToString();
        result[6] = ses.ToString();
        return result;
    }

    private static byte[] Decode(byte[] packet)
    {
        var i = packet.Length - 1;
        while (packet[i] == 0)
        {
            --i;
        }
        var temp = new byte[i + 1];
        Array.Copy(packet, temp, i + 1);
        return temp;
    }
    */
}

