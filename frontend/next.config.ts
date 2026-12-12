import path from "path";
import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  outputFileTracingRoot: path.resolve(__dirname, ".."),
  allowedDevOrigins: [
    "192.168.1.189",
    "192.168.1.189:3000",
    "192.168.1.190",
    "192.168.1.190:3000",
    "192.168.1.160",
    "192.168.1.160:3000",
    "192.168.1.*",
    "localhost",
    "localhost:3000",
    "localhost:3001",
    "127.0.0.1",
    "127.0.0.1:3000",
    "127.0.0.1:3001",
  ],
};

export default nextConfig;
