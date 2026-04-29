export interface DonutChartData {
  name: string;
  value: number;
  percentage: number;
  color: string;
}

export interface DonutChartProps {
  data: DonutChartData[];
  size?: number;
}

export default function DonutChart({ data, size = 200 }: DonutChartProps) {
  if (!data || data.length === 0) {
    return null;
  }

  const radius = size * 0.35;
  const cx = size / 2;
  const cy = size / 2;
  const circumference = 2 * Math.PI * radius;
  const strokeWidth = size * 0.15;

  let cumulativePercentage = 0;

  const totalValue = data.reduce((sum, item) => sum + item.value, 0);

  // Format number to k/m if needed, or just use totalValue
  const formatValue = (val: number) => {
    if (val >= 1000000) return `${(val / 1000000).toFixed(1)}m`;
    if (val >= 1000) return `${(val / 1000).toFixed(1)}k`;
    return val.toString();
  };

  return (
    <div id="dash-donut-chart" className="flex flex-col items-center w-full">
      <div 
        className="relative mb-8" 
        style={{ width: size, height: size }}
      >
        <svg 
          className="w-full h-full transform -rotate-90" 
          viewBox={`0 0 ${size} ${size}`}
        >
          <title>Donut Chart</title>
          {/* Background circle */}
          <circle
            cx={cx}
            cy={cy}
            r={radius}
            fill="none"
            stroke="var(--color-surface-container-high)"
            strokeWidth={strokeWidth}
          />
          
          {/* Data segments */}
          {data.map((item) => {
            const segmentDashArray = (item.percentage / 100) * circumference;
            // The gap is the rest of the circumference
            const dashArray = `${segmentDashArray} ${circumference}`;
            // Offset is negative cumulative percentage
            const offset = -(cumulativePercentage / 100) * circumference;
            
            cumulativePercentage += item.percentage;

            return (
              <circle
                key={item.name}
                cx={cx}
                cy={cy}
                r={radius}
                fill="none"
                stroke={item.color}
                strokeWidth={strokeWidth}
                strokeDasharray={dashArray}
                strokeDashoffset={offset}
                className="transition-all duration-500 ease-in-out"
              />
            );
          })}
        </svg>
        
        {/* Center text */}
        <div className="absolute inset-0 flex flex-col items-center justify-center">
          <span className="text-2xl font-bold font-headline text-on-surface">
            {formatValue(totalValue)}
          </span>
          <span className="text-[10px] font-bold uppercase tracking-widest text-on-surface-variant opacity-70">
            Units
          </span>
        </div>
      </div>

      {/* Legend */}
      <div className="w-full space-y-3">
        {data.map((item) => (
          <div key={item.name} className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <div 
                className="w-3 h-3 rounded-full" 
                style={{ backgroundColor: item.color }}
              />
              <span className="text-xs font-bold text-on-surface">{item.name}</span>
            </div>
            <span className="text-xs font-bold text-on-surface">{item.percentage}%</span>
          </div>
        ))}
      </div>
    </div>
  );
}
