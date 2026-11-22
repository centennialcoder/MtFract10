//The MIT License(MIT)
//Copyright(c) 2016 Mark Scherer

//Permission is hereby granted, free of charge, to any person obtaining a copy of this
//software and associated documentation files (the "Software"), to deal in the Software
//without restriction, including without limitation the rights to use, copy, modify, merge, 
//publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
//to whom the Software is furnished to do so, subject to the following conditions:

//The above copyright notice and this permission notice shall be included in all copies or
//substantial portions of the Software.

//THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, 
//INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
//PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
//FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
//OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
//OTHER DEALINGS IN THE SOFTWARE. 


using System;

namespace MtFract
{
	public class MultiPt
	{
		//a point with representation in several underlying data types
				//2d point using decimals, double

		//private
		private double _x;
		private double _y;
		private decimal _xD;
		private decimal _yD;
		private BigFloat _xB;		//arbitrary precision (deep zoom)
		private BigFloat _yB;

		//properties
		public double x
		{
			get { return _x; }
			set { 
				_x = value; 
				_xD = (decimal)_x;
				_xB = BigFloat.FromDouble(value);
			}
		}
		public decimal xD
		{
			get { return _xD; }
			set { 
				_xD = value; 
				_x = (double)_xD;
				_xB = BigFloat.FromDecimal(value);
			}
		}

		public double y
		{
			get { return _y; }
			set { 
				_y = value;
 				_yD = (decimal)_y;
				_yB = BigFloat.FromDouble(value);
			}
		}
		public decimal yD
		{
			get { return _yD; }
			set { 
				_yD = value; 
				_y = (double)_yD;
				_yB = BigFloat.FromDecimal(value);
			}
		}
		public BigFloat xB
		{
			get { return _xB; }
			set {
				_xB = value;
				_x = value.ToDouble();
				_xD = MultiRect.SafeDecimal(value);
			}
		}
		public BigFloat yB
		{
			get { return _yB; }
			set {
				_yB = value;
				_y = value.ToDouble();
				_yD = MultiRect.SafeDecimal(value);
			}
		}

		//constructors
		public MultiPt(decimal x, decimal y)
		{
			xD = x;
			yD = y;
		}

		public MultiPt(double x, double y)
		{
			this.x = x;
			this.y = y;
		}

		public MultiPt()
			: this(0m, 0m)
		{
			//zero for both params
		}

		public MultiPt(BigFloat x, BigFloat y)
		{
			xB = x;
			yB = y;
		}


		//methods
		public override string ToString()
		{
			//shows every digit the point holds (deep zoom points have many)
			return ToString(Math.Max(_xB.SignificantDigits, _yB.SignificantDigits));
		}

		public string ToString(int digits)
		{
			return string.Format("({0}, {1})", _xB.ToString(digits), _yB.ToString(digits));
		}

	}
}
