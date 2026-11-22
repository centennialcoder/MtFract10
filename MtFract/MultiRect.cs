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
	public class MultiRect
	{
		//Rectangle - supports both fixed point decimal and double fp

		//private
		double _x0, _y0;
		decimal _x0D, _y0D;
		double _width, _height;
		decimal _widthD, _heightD;
		BigFloat _x0B, _y0B;		//top left in arbitrary precision (deep zoom); width/height stay double

		#region //Properties
		
		public double x0
		{
			get { return _x0; }
			set
			{
				_x0 = value;
				_x0D = (decimal)value;
				_x0B = BigFloat.FromDouble(value);
			}
		}

		public double y0
		{
			get { return _y0; }
			set
			{
				_y0 = value;
				_y0D = (decimal)value;
				_y0B = BigFloat.FromDouble(value);
			}
		}

		public decimal x0D
		{
			get { return _x0D; }
			set
			{
				_x0D = value;
				_x0 = (double)value;
				_x0B = BigFloat.FromDecimal(value);
			}
		}

		public decimal y0D
		{
			get { return _y0D; }
			set
			{
				_y0D = value;
				_y0 = (double)value;
				_y0B = BigFloat.FromDecimal(value);
			}
		}

		/// <summary>Left edge in arbitrary precision (setting it also sets x0 and x0D, as near as they can hold).</summary>
		public BigFloat x0B
		{
			get { return _x0B; }
			set
			{
				_x0B = value;
				_x0 = value.ToDouble();
				_x0D = SafeDecimal(value);
			}
		}

		/// <summary>Top edge in arbitrary precision (setting it also sets y0 and y0D, as near as they can hold).</summary>
		public BigFloat y0B
		{
			get { return _y0B; }
			set
			{
				_y0B = value;
				_y0 = value.ToDouble();
				_y0D = SafeDecimal(value);
			}
		}

		public double height
		{
			get { return _height; }
			set { 
				_height = value;
				_heightD = (decimal)value;
			}
		}

		public double width
		{
			get { return _width; }
			set { 
				_width = value;
				_widthD = (decimal)value;
			}
		}

		public decimal heightD
		{
			get { return _heightD; }
			set
			{
				_heightD = value;
				_height = (double)_heightD;
			}
		}

		public decimal widthD
		{
			get { return _widthD; }
			set
			{
				_widthD = value;
				_width = (double)_widthD;
			}
		}

		//calculated readonly
		public DoublePt topLeft
		{
			get { return new DoublePt(_x0, _y0); }
		}

		public DoublePt bottomRight
		{
			get
			{
				return new DoublePt(_x0 + _width, _y0 - _height);
			}
		}

		public DecPt topLeftD
		{
			get { return new DecPt(_x0D, _y0D); }
		}

		/// <summary>Right edge in arbitrary precision.</summary>
		public BigFloat x1B
		{
			get { return _x0B + BigFloat.FromDouble(_width); }
		}

		/// <summary>Bottom edge in arbitrary precision.</summary>
		public BigFloat y1B
		{
			get { return _y0B - BigFloat.FromDouble(_height); }
		}

		public DecPt bottomRightD
		{
			get {
				return new DecPt(_x0D + _widthD, _y0D - _heightD);
			}
		}

		#endregion //Properties

		//constructors
		public MultiRect()
		{
			x0 = 0d;
			y0 = 0d;
			width = 0d;
			height = 0d;
		}

		public MultiRect(double x, double y, double width, double height)
		{
			this.x0 = x;
			this.y0 = y;
			this.width = width;
			this.height = height;
		}

        public MultiRect(Decimal x, Decimal y, Decimal width, Decimal height)
        {
            this.x0D = x;
            this.y0D = y;
            this.widthD = width;
            this.heightD = height;
        }


		#region Methods

		public bool InRect(DoublePt testPt)
		{
			bool bOut = false;
			
			//test point >= topleft, <= bottomright
			if ( (testPt.x >= _x0) &&
					(testPt.x <= bottomRight.x) &&
					(testPt.y <= y0) &&
					(testPt.y >= bottomRight.y) )
			{ bOut = true;}
			return bOut;
		}

		public void Copy(MultiRect newRect)
		{
			//deep copy of newRect into this
			try
			{
				this._x0 = newRect._x0;
				this._y0 = newRect._y0;
				this._x0D = newRect._x0D;
				this._y0D = newRect._y0D;
				this._x0B = newRect._x0B;
				this._y0B = newRect._y0B;
				this._width = newRect._width;
				this._height = newRect._height;
				this._widthD = newRect._widthD;
				this._heightD = newRect._heightD;
			}
			catch (Exception ex) { cErrlog.Log(ex); }
		}

		/// <summary>
		/// Add Point to Rectangle
		/// </summary>
		/// <param name="pt"></param>
		public void AddPoint(System.Drawing.Point pt)
		{
			_x0 = _x0 + pt.X;
			_x0D = _x0D + pt.X;
			_x0B = _x0B + BigFloat.FromDouble(pt.X);
			_y0 = _y0 + pt.Y;
			_y0D = _y0D + pt.Y;
			_y0B = _y0B + BigFloat.FromDouble(pt.Y);
		}

		public override string ToString()
		{
			//enough digits to tell neighboring pixels apart, however deep the view is
			int digits = DigitsFor(_width);
			string sOut = string.Format("({0},{1}) - ({2},{3})",
				_x0B.ToString(digits), _y0B.ToString(digits), x1B.ToString(digits), y1B.ToString(digits));
			return sOut;
		}

		/// <summary>Significant digits needed to show a coordinate when the view is this wide (about 1/1000 of a pixel).</summary>
		public static int DigitsFor(double viewSize)
		{
			double s = Math.Abs(viewSize);
			if (s == 0 || double.IsNaN(s) || double.IsInfinity(s)) return 17;
			return Math.Max(17, (int)Math.Ceiling(-Math.Log10(s)) + 8);
		}

		/// <summary>The decimal nearest to b (0 if b is too small for decimal; the decimal copies are only used for shallow views).</summary>
		public static decimal SafeDecimal(BigFloat b)
		{
			try { return b.ToDecimal(); }
			catch (OverflowException) { return b.Sign < 0 ? decimal.MinValue : decimal.MaxValue; }
		}

		#endregion //Methods
	}
}
