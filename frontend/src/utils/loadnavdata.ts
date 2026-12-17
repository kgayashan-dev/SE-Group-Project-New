// Provides shared loadnavdata helpers used by frontend features.
// utils/loadnavdata.ts
// Finnect Digital Architecture: Dynamic navigation and access loader
import { getApiBaseUrl } from "@/app/login/action";

export interface SystemFunctionAccess {
  FunctionID: number;
  FunctionName: string;
  NavigationURL?: string;
  URL?: string;
  DisplayOrder?: number;
  SortOrder?: number;
  MenuID?: number;
  ModuleID?: number;
  ModuleName?: string;
  Module?: string;
  AccessID?: number;
}

export const fetchMenuData = async (
  menuId: string = "0"
): Promise<{ success: boolean; data?: SystemFunctionAccess[]; error?: string }> => {
  try {
    const apiUrl = getApiBaseUrl();
    const response = await fetch(`${apiUrl}/api/Auth/GetMenuID`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      cache: "no-store",
      body: JSON.stringify({ menuId }),
      credentials: "include",
    });

    if (response.status === 401) {
      return { success: false, error: "Unauthorized" };
    }

    if (!response.ok) {
      const text = await response.text();
      let errorMsg = `Request failed with status ${response.status}`;
      try {
        const errorData = JSON.parse(text);
        if (errorData?.message) errorMsg = errorData.message;
      } catch {
        if (text) errorMsg = text.slice(0, 200);
      }
      return { success: false, error: errorMsg };
    }

    const data = await response.json();
    const items = Array.isArray(data) ? data : [];
    if (typeof window !== "undefined") {
      // console.log(`[loadnavdata] Loaded ${items.length} functions for menuId=${menuId}:`, items.map((x: SystemFunctionAccess) => x.FunctionID ?? (x as unknown as Record<string, unknown>).functionID));
    }
    return { success: true, data: items };
  } catch (error) {
    const isAbort =
      (error as Error)?.name === "AbortError" ||
      error === "ACCOUNT_SWITCHED" ||
      error === "PAGE_UNLOADING" ||
      (error instanceof TypeError && error.message === "Failed to fetch");
    if (typeof window !== "undefined" && !isAbort) {
      console.error("[loadnavdata] Error fetching menu data:", error);
    }
    return {
      success: false,
      error: isAbort
        ? "Request cancelled"
        : error instanceof Error
          ? error.message
          : "Unknown error loading access permissions",
    };
  }
};

// Loads the data needed for load access data.
export const loadAccessData = () => fetchMenuData("0");
