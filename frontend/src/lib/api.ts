// Provides shared api helpers used by frontend features.
const API_BASE_URL = process.env.NEXT_PUBLIC_API_URL || 'http://localhost:5038';

export interface HealthStatus {
  status: string;
  service: string;
  timestamp: string;
  version: string;
  environment: string;
}

export interface FeatureItem {
  id: number;
  title: string;
  description: string;
  icon: string;
}

// Loads the data needed for fetch health status.
export async function fetchHealthStatus(): Promise<HealthStatus> {
  const response = await fetch(`${API_BASE_URL}/api/Health`, {
    headers: {
      'Content-Type': 'application/json',
    },
    cache: 'no-store',
  });

  if (!response.ok) {
    throw new Error(`API health check failed with status: ${response.status}`);
  }

  return response.json();
}

// Loads the data needed for fetch features.
export async function fetchFeatures(): Promise<FeatureItem[]> {
  const response = await fetch(`${API_BASE_URL}/api/Health/features`, {
    headers: {
      'Content-Type': 'application/json',
    },
    cache: 'no-store',
  });

  if (!response.ok) {
    throw new Error(`API features fetch failed with status: ${response.status}`);
  }

  return response.json();
}
