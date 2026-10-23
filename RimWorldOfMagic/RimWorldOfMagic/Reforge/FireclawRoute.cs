#if RW17
using System;
using System.Collections.Generic;
using Verse;
namespace TorannMagic.Reforge
{
    // Integer DDA with signed half-away ties. The input orientation is authoritative.
    internal static class FireclawRoute
    {
        private static long Round(long a,long b)=>checked(Math.Sign(a)*((2*Math.Abs(a)+b)/(2*b)));
        private static bool Inside(IntVec3 p,int width,int height)=>p.y==0&&p.x>=0&&p.z>=0&&p.x<width&&p.z<height;
        private static List<IntVec3> Line(IntVec3 start,IntVec3 end,IntVec3 source,int budget,int width,int height)
        {
            var result=new List<IntVec3>();
            long dx=(long)end.x-start.x,dz=(long)end.z-start.z,m=Math.Max(Math.Abs(dx),Math.Abs(dz));
            for(long k=1;k<=m&&k<=budget;k++)
            {
                var p=new IntVec3(checked(start.x+(int)Round(checked(k*dx),m)),0,checked(start.z+(int)Round(checked(k*dz),m)));
                long sx=(long)p.x-source.x,sz=(long)p.z-source.z;
                if(!Inside(p,width,height)||checked(sx*sx+sz*sz)>1600)break;
                if(p==source)break;
                result.Add(p);
            }
            return result;
        }
        internal static List<IntVec3>[] Build(IntVec3 source,IntVec3 impact,int width,int height)
        {
            var routes=new[]{new List<IntVec3>(),new List<IntVec3>(),new List<IntVec3>()};
            if(width<=0||height<=0||!Inside(source,width,height)||!Inside(impact,width,height))return routes;
            try
            {
                routes[0]=Line(source,impact,source,40,width,height);
                int n=routes[0].Count;if(n<2)return routes;
                int b=Math.Max(1,n/3),r=n-b;var branch=routes[0][b-1];var end=routes[0][n-1];
                long x=(long)end.x-branch.x,z=(long)end.z-branch.z;
                for(int head=1;head<=2;head++)
                {
                    long sign=head==1?1:-1;
                    var side=new IntVec3(checked(branch.x+(int)Round(checked(965926*x-sign*258819*z),1000000)),0,
                        checked(branch.z+(int)Round(checked(sign*258819*x+965926*z),1000000)));
                    routes[head]=Line(branch,side,source,r,width,height);
                }
                return routes;
            }
            catch(OverflowException){return new[]{new List<IntVec3>(),new List<IntVec3>(),new List<IntVec3>()};}
        }
    }
}
#endif
