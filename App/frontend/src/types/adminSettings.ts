import { ScoreWeights } from './recommendation';

export interface WeatherScore { sheltered: number; outdoor: number }

export interface WeatherRules {
  rainProbThreshold: number;
  hotTempC: number;
  uvIndexThreshold: number;
  windKmhThreshold: number;
  rain: WeatherScore;
  hot: WeatherScore;
  windy: WeatherScore;
  nice: WeatherScore;
}

export interface AdminSettings {
  commissionRate: number;
  bookingHoldMinutes: number;
  defaultRadiusKm: number;
  timeWindowHours: number;
  topK: number;
  weights: ScoreWeights;
  weatherRules: WeatherRules;
}

export interface AdminSettingsResponse {
  settings: AdminSettings;
  defaults: AdminSettings;
  llmConfigured: boolean;
  llmModel: string | null;
  updatedAt: string | null;
}
