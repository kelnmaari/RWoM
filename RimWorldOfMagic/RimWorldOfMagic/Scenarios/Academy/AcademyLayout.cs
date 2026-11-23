using System;
namespace TorannMagic
{
    public static class AcademyLayout
    {
        public const int Radius=49;
        public static double Distance(int x,int z)=>Math.Sqrt(x*x+z*z);
        public static int Sector(int x,int z){var a=Math.Atan2(z,x);if(a<0)a+=Math.PI*2;return (int)Math.Floor(a/(Math.PI/12)+.5)%24;}
        public static bool Safe(int sector)=>sector>=16&&sector<=20;
        public static int CorridorGroup(int s)=>s>=21?0:s>=16?4:s/4;
        public static bool Roofed(int x,int z){var r=Distance(x,z);return r>=23&&r<=49;}
        public static bool Wall(int x,int z)
        {
            var r=Distance(x,z);if(r>49||r<23)return false;
            if(r>=47||r<=24||r>=31&&r<=32)return true;
            var sector=Sector(x,z);
            foreach(var delta in new[]{(1,0),(-1,0),(0,1),(0,-1)}){
                var other=Sector(x+delta.Item1,z+delta.Item2);
                if(r>32&&sector!=other||r>24&&r<31&&CorridorGroup(sector)!=CorridorGroup(other))return true;
            }
            return r>=39&&r<=40&&(sector==5||sector==7||sector==17||sector==19||sector==20||sector==21||sector==22);
        }
    }
}
