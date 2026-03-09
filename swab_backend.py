# import sys
# import os
# import time

# # --- LOGGING SETUP (MUST BE FIRST) ---
# # We define this BEFORE any major imports to catch import errors
# LOG_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "py_debug.txt")

# def log_to_file(msg):
#     try:
#         timestamp = time.strftime("%H:%M:%S", time.localtime())
#         with open(LOG_FILE, "a") as f:
#             f.write(f"[{timestamp}] {msg}\n")
#     except:
#         pass

# log_to_file("--- BACKEND STARTING ---")

# # --- SAFE IMPORTS ---
# try:
#     # [FIX] Manually add cv2 DLL path for Embedded Python (Windows 3.8+)
#     if os.name == 'nt' and hasattr(os, 'add_dll_directory'):
#         # Try to robustly find site-packages/cv2 and add it
#         try:
#             import importlib.util
#             spec = importlib.util.find_spec('cv2')
#             if spec is not None and spec.submodule_search_locations:
#                 cv2_path = spec.submodule_search_locations[0]
#                 os.add_dll_directory(cv2_path)
#                 log_to_file(f"Added DLL Directory: {cv2_path}")
                
#                 # Also check for .libs folder which is sometimes grouped with cv2
#                 libs_dir = os.path.join(os.path.dirname(cv2_path), "opencv_python.libs")
#                 if os.path.isdir(libs_dir):
#                     os.add_dll_directory(libs_dir)
#                     log_to_file(f"Added DLL Directory: {libs_dir}")
#         except Exception as e:
#             log_to_file(f"DLL Path Fix Warning: {e}")

#     import numpy as np
#     import cv2
#     import json
#     import mediapipe as mp
#     import math
#     try:
#         import pyrealsense2 as rs
#     except ImportError:
#         log_to_file("Warning: pyrealsense2 not found (OK if using External Mode)")
#         rs = None

#     log_to_file("Imports successful.")
# except Exception as e:
#     log_to_file(f"CRITICAL IMPORT ERROR: {e}")
#     raise e

# # --- Logic from Main Program ---
# class CottonSwabTracker:
#     def __init__(self, external_mode=False):
#         log_to_file(f"CottonSwabTracker __init__ called. External={external_mode}")
#         self.base_dir = os.path.dirname(os.path.abspath(__file__))
#         self.CONFIG_FILE = os.path.join(self.base_dir, "config.json")
#         self.color_file = os.path.join(self.base_dir, "tracker_colors.json")
        
#         self.external_mode = external_mode
#         self.WIDTH, self.HEIGHT = 640, 480
#         self.FPS = 30
        
#         self.pipeline = None
#         self.hands = None
#         self.depth_scale = 0.001
        
#         # State
#         self.latest_color_image = None
#         self.color_ranges = [] 
#         self.latest_result = (0.0, 0.0, 0.0) 
#         self.mouse_set = False
#         self.window_name = 'RealSense Color Tracking'
#         self.last_click_pos = None # Store click pos

#         self.load_colors()

#         # 1. MediaPipe Setup
#         try:
#             self.mp_hands = mp.solutions.hands
#             self.hands = self.mp_hands.Hands(
#                 static_image_mode=False,
#                 max_num_hands=2,
#                 min_detection_confidence=0.5, 
#                 min_tracking_confidence=0.5,
#                 model_complexity=1
#             )
#             log_to_file("MediaPipe Loaded.")
#         except Exception as e:
#             log_to_file(f"MediaPipe Failed: {e}")
#             self.hands = None

#         if self.external_mode:
#             log_to_file("External Mode: Camera initialization skipped.")
#             self.depth_scale = 0.001 

#     def mouse_callback(self, event, x, y, flags, param):
#         if event == cv2.EVENT_LBUTTONDOWN:
#             self.do_pick_color(x, y)

#     def do_pick_color(self, x, y):
#         self.last_click_pos = (x, y) # Save for visualization
#         if self.latest_color_image is not None:
#             try:
#                 # Get pixel color (Handle edge cases where click is out of bounds)
#                 if y < self.HEIGHT and x < self.WIDTH:
#                     bgr = self.latest_color_image[y, x]
#                     hsv_pixel = cv2.cvtColor(np.uint8([[bgr]]), cv2.COLOR_BGR2HSV)[0][0]
#                     log_to_file(f"Clicked at ({x},{y}). HSV: {hsv_pixel}")
                    
#                     # Define range (WIDER RANGE for better detection)
#                     h, s, v = int(hsv_pixel[0]), int(hsv_pixel[1]), int(hsv_pixel[2])
                    
#                     # Hue +/- 20, Sat/Val +/- 80 (Wide tolerance)
#                     lower = np.array([max(0, h-20), max(20, s-80), max(20, v-80)])
#                     upper = np.array([min(180, h+20), 255, 255])
                    
#                     log_to_file(f"New Range TipA: Lower={lower}, Upper={upper}")
#                     self.color_ranges = [(lower, upper)]
                    
#                     # Save to file
#                     self.save_colors(lower, upper)
#             except Exception as e:
#                 log_to_file(f"Pick Color Error: {e}")

#     def save_colors(self, lower, upper):
#         try:
#             data = {}
#             if os.path.exists(self.color_file):
#                 with open(self.color_file, 'r') as f:
#                     try: 
#                         loaded = json.load(f)
#                         if isinstance(loaded, dict):
#                             data = loaded
#                     except: pass
            
#             # Save as standard Python types (int) to avoid numpy serialization errors
#             data["TipA"] = {
#                 "h_min": int(lower[0]), "h_max": int(upper[0]),
#                 "s_min": int(lower[1]), "s_max": int(upper[1]),
#                 "v_min": int(lower[2]), "v_max": int(upper[2])
#             }
            
#             with open(self.color_file, 'w') as f:
#                 json.dump(data, f, indent=4)
#             log_to_file("Colors saved to tracker_colors.json")
#         except Exception as e:
#             log_to_file(f"Save Error: {e}")

#     def process_external_frame(self, color_image, depth_image):
#         if color_image is None or depth_image is None:
#             return 0.0, 0.0, 0.0
        
#         try:
#             # FIX: Update internal resolution to match incoming frame
#             # Otherwise clicks outside 640x480 are ignored
#             h, w, c = color_image.shape
#             self.WIDTH, self.HEIGHT = w, h
            
#             color_image = cv2.flip(color_image, 0) 
#             # depth_image = cv2.flip(depth_image, 0) # FIX: Don't flip depth if it causes misalignment
            
#             # Reverted Horizontal Flip based on user feedback
#             # depth_image = cv2.flip(depth_image, 1) 
            
#             color_image = cv2.cvtColor(color_image, cv2.COLOR_RGB2BGR)

#             self.latest_color_image = color_image 
#             x, y, z = self._process_logic(color_image, depth_image)
#             return x, y, z
#         except Exception as e:
#             log_to_file(f"Frame Process Error: {e}")
#             return 0.0, 0.0, 0.0

#     def update(self):
#         # Return the latest calculated result
#         return self.latest_result

#     def load_colors(self):
#         try:
#             if os.path.exists(self.color_file):
#                 with open(self.color_file, 'r') as f:
#                     data = json.load(f)
#                     if isinstance(data, dict) and "TipA" in data:
#                         c = data["TipA"]
#                         lower = np.array([c["h_min"], c["s_min"], c["v_min"]])
#                         upper = np.array([c["h_max"], c["s_max"], c["v_max"]])
#                         self.color_ranges = [(lower, upper)]
#                         log_to_file(f"Loaded TipA Colors.")
#         except Exception as e:
#             log_to_file(f"Load Colors Failed: {e}")

#     def _process_logic(self, raw_color_image, depth_array):
#         display_image = raw_color_image.copy()
#         target_x, target_y, target_z = 0.0, 0.0, 0.0

#         if not self.mouse_set:
#             cv2.namedWindow(self.window_name)
#             cv2.setMouseCallback(self.window_name, self.mouse_callback)
#             self.mouse_set = True

#         # 0. HAND MASKING Layer
#         # To prevent hands (green gloves/bones) from being detected as the marker,
#         # we blackout the hand regions before color processing.
#         mask_input = raw_color_image.copy()
        
#         if self.hands:
#             # We need RGB for MediaPipe
#             rgb = cv2.cvtColor(raw_color_image, cv2.COLOR_BGR2RGB)
#             results = self.hands.process(rgb)
            
#             if results.multi_hand_landmarks:
#                 for hand_landmarks in results.multi_hand_landmarks:
#                     # FIX: Use Convex Hull (Tight Polygon) instead of Bounding Box
#                     # This prevents the mask from covering the gap between fingers (where swab usually is)
#                     h, w, c = raw_color_image.shape
#                     landmarks_list = []
                    
#                     for lm in hand_landmarks.landmark:
#                         x, y = int(lm.x * w), int(lm.y * h)
#                         landmarks_list.append((x, y))
                    
#                     if landmarks_list:
#                         hull_points = cv2.convexHull(np.array(landmarks_list, dtype=np.int32))
                        
#                         # Draw BLACK POLYGON over hand on the input image
#                         cv2.fillConvexPoly(mask_input, hull_points, (0, 0, 0))
                        
#                         # Debug visualization (Show the tight mask boundary)
#                         cv2.polylines(display_image, [hull_points], True, (0, 0, 255), 2)
                        
#                         # optional: Put text near the top-most point
#                         top_point = tuple(hull_points[hull_points[:, :, 1].argmin()][0])
#                         cv2.putText(display_image, "HAND MASK", (top_point[0], top_point[1]-10), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (0,0,255), 1)

#         # Color Tracking (TipA)
#         try:
#             if self.color_ranges:
#                 # Use the MASKED input for HSV detection
#                 hsv = cv2.cvtColor(mask_input, cv2.COLOR_BGR2HSV)
#                 mask = cv2.inRange(hsv, self.color_ranges[0][0], self.color_ranges[0][1])
                
#                 mask = cv2.erode(mask, None, iterations=2)
#                 mask = cv2.dilate(mask, None, iterations=2)
                
#                 contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
                
#                 if contours:
#                     c = max(contours, key=cv2.contourArea)
#                     if cv2.contourArea(c) > 50:
#                         bx, by, bw, bh = cv2.boundingRect(c)
#                         ((x, y), radius) = cv2.minEnclosingCircle(c)
#                         M = cv2.moments(c)
                        
#                         if M["m00"] > 0:
#                             cx = int(M["m10"] / M["m00"])
#                             cy = int(M["m01"] / M["m00"])
                            
#                             cv2.circle(display_image, (int(x), int(y)), int(radius), (0, 255, 255), 2)
#                             cv2.circle(display_image, (cx, cy), 5, (0, 0, 255), -1)
                            
#                             if depth_array is not None:
#                                 # 1. Check if Frame is Empty
#                                 if np.count_nonzero(depth_array) == 0:
#                                     log_to_file("WARNING: Depth Frame is completely empty (All Zeros)!")
#                                     target_z = 0.0
#                                 else:
#                                     d_cx = min(max(cx, 0), self.WIDTH - 1)
#                                     d_cy = min(max(cy, 0), self.HEIGHT - 1)
                                    
#                                     # 2. ROBUST DEPTH: Region-of-Interest (ROI) Median
#                                     # Instead of checking one pixel, check the whole object area
#                                     # Clamp ROI
#                                     bx = max(0, bx)
#                                     by = max(0, by)
#                                     bw = min(bw, self.WIDTH - bx)
#                                     bh = min(bh, self.HEIGHT - by)
                                    
#                                     found_valid = False
#                                     d_val = 0
                                    
#                                     if bw > 0 and bh > 0:
#                                         roi_depth = depth_array[by:by+bh, bx:bx+bw]
#                                         valid_pixels = roi_depth[roi_depth > 0]
                                        
#                                         if len(valid_pixels) > 0:
#                                             # FIX: Use MINIMUM valid depth instead of Median.
#                                             # The swab is thin, so most pixels in the box might be background (wall).
#                                             # We want the closest object (the swab).
#                                             d_val = np.min(valid_pixels) 
#                                             found_valid = True
#                                             cv2.rectangle(display_image, (bx, by), (bx+bw, by+bh), (0, 255, 0), 1)
#                                         else:
#                                             found_valid = False
#                                     else:
#                                         found_valid = False
                                    
#                                     depth_m = d_val * self.depth_scale
                                    
#                                     # DEBUG: Show Raw Value
#                                     cv2.putText(display_image, f"Raw Depth: {d_val}", (10, 60), 
#                                               cv2.FONT_HERSHEY_SIMPLEX, 0.7, (255, 255, 0), 2)

#                                     if found_valid:
#                                         # 3. Z-FILTER: Ignore if too far (likely background)
#                                         if depth_m > 2.0: 
#                                             # Keep previous Z if jump is too big
#                                             target_z = self.latest_result[2] 
#                                             cv2.putText(display_image, f"Z: Ignored ({depth_m:.2f}m > 2.0m)", (10, 30), 
#                                                       cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)
#                                         else:
#                                             target_z = depth_m
#                                             # Use standard pinhole model projection
#                                             # FIX: INVERT X AXIS (Multiply by -1)
#                                             target_x = -(d_cx - self.WIDTH/2) * depth_m / 600.0 
#                                             target_y = (d_cy - self.HEIGHT/2) * depth_m / 600.0
                                            
#                                             cv2.putText(display_image, f"Z: {target_z:.3f}m", (10, 30), 
#                                                       cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 0), 2)
#                                     else:
#                                         target_z = self.latest_result[2] # Fallback to last known
#                                         cv2.putText(display_image, "Z: LOST (Depth Hole)", (10, 30), 
#                                                   cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)
                                
#                             else:
#                                 log_to_file("Depth Array is NONE!")
#                                 target_z = 0.0
#                 else:
#                     cv2.putText(display_image, "NO TARGET", (50, 100), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)

#             else:
#                  cv2.putText(display_image, "CLICK OBJECT TO TRACK", (50, 240), cv2.FONT_HERSHEY_SIMPLEX, 1, (0,0,255), 2)

#             # --- VISUAL CONFIRMATION ---
#             cv2.putText(display_image, "MODE: SMOOTHING ON", (10, self.HEIGHT - 20), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 255), 2)
            
#             # --- SHOW CLICK POINT ---
#             if self.last_click_pos:
#                 cv2.circle(display_image, self.last_click_pos, 10, (0, 0, 255), 2)

#         except Exception as e:
#              log_to_file(f"Tracking Loop Error: {e}")

#         cv2.imshow(self.window_name, display_image)
        
#         # DEBUG: Show Depth Map Overlay to check orientation
#         if depth_array is not None:
#              # Normalize depth for visualization (0-2m range mostly)
#              d_vis = cv2.convertScaleAbs(depth_array, alpha=255/4000.0) # Map 0-4m to 0-255
#              d_vis = cv2.applyColorMap(d_vis, cv2.COLORMAP_JET)
#              d_small = cv2.resize(d_vis, (160, 120))
             
#              # Overlay at bottom-right
#              h, w, _ = display_image.shape
#              display_image[h-120:h, w-160:w] = d_small
#              cv2.rectangle(display_image, (w-160, h-120), (w, h), (255, 255, 255), 1)
#              cv2.putText(display_image, "DEPTH MAP", (w-150, h-10), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255,255,255), 1)
             
#              # Re-show with overlay
#              cv2.imshow(self.window_name, display_image)

#         cv2.waitKey(1)
        
#         # 4. SMOOTHING (Simple Lerp)
#         alpha = 0.3 # 30% new, 70% old -> Strong smoothing
#         lx, ly, lz = self.latest_result
        
#         # If signal was lost (0,0,0), snap immediately, otherwise smooth
#         if lx == 0 and ly == 0:
#             self.latest_result = (target_x, target_y, target_z)
#         else:
#             new_x = lx * (1 - alpha) + target_x * alpha
#             new_y = ly * (1 - alpha) + target_y * alpha
#             new_z = lz * (1 - alpha) + target_z * alpha
#             self.latest_result = (new_x, new_y, new_z)
            
#         return self.latest_result

#     def close(self):
#         log_to_file("Closing...")
#         cv2.destroyAllWindows()

# # --- EXPORTED FUNCTIONS (THE PART THAT WAS MISSING) ---
# tracker = None

# def create_tracker(external=False):
#     global tracker
#     if tracker: 
#         try: tracker.close()
#         except: pass
#     try:
#         tracker = CottonSwabTracker(external_mode=external)
#         return tracker
#     except Exception as e:
#         log_to_file(f"Create Init Error: {e}")
#         return None

# def update_tracker():
#     if tracker: return tracker.update()
#     return 0.0, 0.0, 0.0

# def process_frame(w, h, c_bytes, d_bytes):
#     if not tracker: return 0.0, 0.0, 0.0
#     try:
#         # Reconstruct numpy arrays from bytes
#         color_img = np.frombuffer(c_bytes, dtype=np.uint8).reshape((h, w, 3))
#         depth_img = np.frombuffer(d_bytes, dtype=np.uint16).reshape((h, w))
#         return tracker.process_external_frame(color_img, depth_img)
#     except Exception as e:
#         log_to_file(f"Process Frame Bridge Error: {e}")
#         return 0.0, 0.0, 0.0

# def get_hand_data(hand_id):
#     # This backend focuses on cotton swab, not hands
#     return None

# def pick_color(x, y):
#     # This is handled by internal mouse callback now, 
#     # but we keep interface valid to prevent DLL crash if called
#     if tracker:
#         # Simulate a click via callback logic
#         log_to_file(f"DLL requested pick_color at {x},{y}")
#         tracker.do_pick_color(x, y)

# def clear_colors():
#     if tracker:
#         tracker.color_ranges = []
#         log_to_file("Colors cleared via DLL.")

# def close_tracker():
#     global tracker
#     if tracker: 
#         tracker.close()
#         tracker = None



import sys
import os
import time
import numpy as np
import cv2
import json
import mediapipe as mp
import math

# --- LOGGING SETUP ---
LOG_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "py_debug.txt")

def log_to_file(msg):
    try:
        timestamp = time.strftime("%H:%M:%S", time.localtime())
        with open(LOG_FILE, "a") as f:
            f.write(f"[{timestamp}] {msg}\n")
    except:
        pass

log_to_file("--- BACKEND STARTING: HAND MASK REMOVED ---")

# --- SAFE IMPORTS & DLL FIX ---
try:
    if os.name == 'nt' and hasattr(os, 'add_dll_directory'):
        try:
            import importlib.util
            spec = importlib.util.find_spec('cv2')
            if spec is not None and spec.submodule_search_locations:
                cv2_path = spec.submodule_search_locations[0]
                os.add_dll_directory(cv2_path)
                libs_dir = os.path.join(os.path.dirname(cv2_path), "opencv_python.libs")
                if os.path.isdir(libs_dir):
                    os.add_dll_directory(libs_dir)
        except Exception as e:
            log_to_file(f"DLL Path Fix Warning: {e}")

    log_to_file("Imports successful.")
except Exception as e:
    log_to_file(f"CRITICAL IMPORT ERROR: {e}")
    raise e

class CottonSwabTracker:
    def __init__(self, external_mode=False):
        log_to_file(f"CottonSwabTracker __init__ called. External={external_mode}")
        self.base_dir = os.path.dirname(os.path.abspath(__file__))
        self.color_file = os.path.join(self.base_dir, "tracker_colors.json")
        
        self.external_mode = external_mode
        self.WIDTH, self.HEIGHT = 640, 480
        self.depth_scale = 0.001
        
        # --- State ---
        self.latest_color_image = None
        self.color_ranges = [] 
        self.latest_result = (0.0, 0.0, 0.0) 
        self.mouse_set = False
        self.window_name = 'RealSense Color Tracking'
        self.last_click_pos = None
        
        # [Smoothing Toggle]
        self.use_smoothing = True 

        self.load_colors()

    def mouse_callback(self, event, x, y, flags, param):
        if event == cv2.EVENT_LBUTTONDOWN:
            self.do_pick_color(x, y)

    def do_pick_color(self, x, y):
        self.last_click_pos = (x, y)
        if self.latest_color_image is not None:
            try:
                if y < self.HEIGHT and x < self.WIDTH:
                    bgr = self.latest_color_image[y, x]
                    hsv_pixel = cv2.cvtColor(np.uint8([[bgr]]), cv2.COLOR_BGR2HSV)[0][0]
                    h, s, v = int(hsv_pixel[0]), int(hsv_pixel[1]), int(hsv_pixel[2])
                    lower = np.array([max(0, h-20), max(20, s-80), max(20, v-80)])
                    upper = np.array([min(180, h+20), 255, 255])
                    self.color_ranges = [(lower, upper)]
                    self.save_colors(lower, upper)
            except Exception as e:
                log_to_file(f"Pick Color Error: {e}")

    def save_colors(self, lower, upper):
        try:
            data = {}
            if os.path.exists(self.color_file):
                with open(self.color_file, 'r') as f:
                    try: data = json.load(f)
                    except: pass
            data["TipA"] = {
                "h_min": int(lower[0]), "h_max": int(upper[0]),
                "s_min": int(lower[1]), "s_max": int(upper[1]),
                "v_min": int(lower[2]), "v_max": int(upper[2])
            }
            with open(self.color_file, 'w') as f:
                json.dump(data, f, indent=4)
        except Exception as e:
            log_to_file(f"Save Error: {e}")

    def load_colors(self):
        try:
            if os.path.exists(self.color_file):
                with open(self.color_file, 'r') as f:
                    data = json.load(f)
                    if isinstance(data, dict) and "TipA" in data:
                        c = data["TipA"]
                        lower = np.array([c["h_min"], c["s_min"], c["v_min"]])
                        upper = np.array([c["h_max"], c["s_max"], c["v_max"]])
                        self.color_ranges = [(lower, upper)]
        except Exception as e:
            log_to_file(f"Load Colors Failed: {e}")

    def process_external_frame(self, color_image, depth_image):
        if color_image is None or depth_image is None:
            return 0.0, 0.0, 0.0
        try:
            h, w, c = color_image.shape
            self.WIDTH, self.HEIGHT = w, h
            color_image = cv2.flip(color_image, 0) 
            color_image = cv2.cvtColor(color_image, cv2.COLOR_RGB2BGR)
            self.latest_color_image = color_image 
            return self._process_logic(color_image, depth_image)
        except Exception as e:
            log_to_file(f"Frame Process Error: {e}")
            return 0.0, 0.0, 0.0

    def _process_logic(self, raw_color_image, depth_array):
        display_image = raw_color_image.copy()
        target_x, target_y, target_z = 0.0, 0.0, 0.0

        if not self.mouse_set:
            cv2.namedWindow(self.window_name)
            cv2.setMouseCallback(self.window_name, self.mouse_callback)
            self.mouse_set = True

        # --- KEYBOARD TOGGLE ---
        key = cv2.waitKey(1) & 0xFF
        if key == ord('s') or key == ord('S'):
            self.use_smoothing = not self.use_smoothing
            log_to_file(f"Smoothing toggled to: {self.use_smoothing}")

        # [REMOVED] Hand Masking Logic - Now processing full image
        
        # Color Tracking
        if self.color_ranges:
            hsv = cv2.cvtColor(raw_color_image, cv2.COLOR_BGR2HSV)
            mask = cv2.inRange(hsv, self.color_ranges[0][0], self.color_ranges[0][1])
            mask = cv2.erode(mask, None, iterations=2)
            mask = cv2.dilate(mask, None, iterations=2)
            contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
            
            if contours:
                c = max(contours, key=cv2.contourArea)
                if cv2.contourArea(c) > 50:
                    bx, by, bw, bh = cv2.boundingRect(c)
                    ((cx_f, cy_f), radius) = cv2.minEnclosingCircle(c)
                    cx, cy = int(cx_f), int(cy_f)
                    
                    cv2.circle(display_image, (cx, cy), int(radius), (0, 255, 255), 2)
                    
                    if depth_array is not None:
                        # 使用 ROI 最小值獲取棉花棒深度
                        roi_depth = depth_array[max(0,by):min(self.HEIGHT,by+bh), max(0,bx):min(self.WIDTH,bx+bw)]
                        valid_pixels = roi_depth[roi_depth > 0]
                        if len(valid_pixels) > 0:
                            d_val = np.min(valid_pixels)
                            depth_m = d_val * self.depth_scale
                            if depth_m <= 2.0:
                                target_z = depth_m
                                target_x = -(cx - self.WIDTH/2) * depth_m / 600.0 
                                target_y = (cy - self.HEIGHT/2) * depth_m / 600.0
                                cv2.putText(display_image, f"Z: {target_z:.3f}m", (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 0), 2)
        
        # UI UPDATES
        status_text = "MODE: SMOOTHING ON (Press S)" if self.use_smoothing else "MODE: RAW DATA (Press S)"
        status_color = (0, 255, 255) if self.use_smoothing else (0, 0, 255)
        cv2.putText(display_image, status_text, (10, self.HEIGHT - 20), cv2.FONT_HERSHEY_SIMPLEX, 0.6, status_color, 2)
        cv2.putText(display_image, "HAND MASK: DISABLED", (10, self.HEIGHT - 45), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (0, 255, 0), 2)
        
        if self.last_click_pos:
            cv2.circle(display_image, self.last_click_pos, 10, (0, 0, 255), 2)

        cv2.imshow(self.window_name, display_image)

        # SMOOTHING LOGIC
        lx, ly, lz = self.latest_result
        if not self.use_smoothing or (lx == 0 and ly == 0):
            self.latest_result = (target_x, target_y, target_z)
        else:
            alpha = 0.3
            self.latest_result = (
                lx * (1 - alpha) + target_x * alpha,
                ly * (1 - alpha) + target_y * alpha,
                lz * (1 - alpha) + target_z * alpha
            )
            
        return self.latest_result

    def update(self):
        return self.latest_result

    def close(self):
        cv2.destroyAllWindows()

# --- DLL BRIDGE FUNCTIONS ---
tracker = None

def create_tracker(external=False):
    global tracker
    if tracker: tracker.close()
    tracker = CottonSwabTracker(external_mode=external)
    return tracker

def update_tracker():
    return tracker.update() if tracker else (0.0, 0.0, 0.0)

def process_frame(w, h, c_bytes, d_bytes):
    if not tracker: return 0.0, 0.0, 0.0
    color_img = np.frombuffer(c_bytes, dtype=np.uint8).reshape((h, w, 3))
    depth_img = np.frombuffer(d_bytes, dtype=np.uint16).reshape((h, w))
    return tracker.process_external_frame(color_img, depth_img)

def pick_color(x, y):
    if tracker: tracker.do_pick_color(x, y)

def clear_colors():
    if tracker: tracker.color_ranges = []

def close_tracker():
    global tracker
    if tracker:
        tracker.close()
        tracker = None