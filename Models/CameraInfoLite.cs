using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace App_Photobooth.Models
{
    public class CameraInfoLite
    {
        public int Index { get; init; }
        public string Device { get; init; } = "";   // tên model
        public string Serial { get; init; } = "";   // BodyIDEx
        public override string ToString() => $"{Device} ({Serial})";
    }
}
