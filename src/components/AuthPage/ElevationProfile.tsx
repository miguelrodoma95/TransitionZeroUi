export function ElevationProfile() {
  return (
    <svg
      viewBox="0 0 600 64"
      preserveAspectRatio="none"
      style={{
        width: "100%",
        height: "100%",
      }}
    >
      {/* Elevation line */}
      <polyline
        points="0,45 50,38 100,42 150,35 200,32 250,28 300,25 350,30 400,22 450,28 500,20 550,25 600,18"
        fill="none"
        stroke="#3d5a75"
        strokeWidth="1.5"
        vectorEffect="non-scaling-stroke"
      />

      {/* Three mint dots */}
      <circle cx="150" cy="35" r="4" fill="#8fe3b4" />
      <circle cx="350" cy="30" r="4" fill="#8fe3b4" />
      <circle cx="550" cy="25" r="4" fill="#8fe3b4" />
    </svg>
  );
}
