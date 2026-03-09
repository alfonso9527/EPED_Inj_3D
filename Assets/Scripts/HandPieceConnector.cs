using System;
using System.Collections.Generic;
using System.Numerics;
using UnityEngine;
using UnityEngine.UI;

public class HandPieceConnector : MonoBehaviour
{
    [Header("General")]
    public GameObject currentHandPiece = null;
    public OrionWrapper.SyringeType currentSyringeType = OrionWrapper.SyringeType.None;
    [Header("ZCalibration")]
    public Image IMG_ZCalibration_Hint;
    public Image IMG_ZCalibration_Result;
    public Sprite[] Sprite_CalibrationPoint;
    private int currentCalibrationIndex = 0;
    private bool IsFixCalibration = false;
    Color Color_Result = Color.white;

    //Unity 基本函數
    private void Start()
    {
        if (OrionWrapper.Instance == null)
        {
            Debug.LogError("OrionWrapper 未正確初始化!");
        }
        else
        {
            OrionWrapper.Instance.HandPiece = currentHandPiece;
            OrionWrapper.Instance.syringeType = currentSyringeType;
            OrionWrapper.Instance.SwitchHandPiece();
            OrionWrapper.Instance.StartTrackingLoop();
        }
        //Z校正使用
        if (Sprite_CalibrationPoint != null && IMG_ZCalibration_Hint != null)
        {
            IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[0];
            Debug.Log($"已切換圖片為{IMG_ZCalibration_Hint.sprite}");
        }
        return;
    }
    private void OnDestroy()
    {
        if (OrionWrapper.Instance != null || OrionWrapper.Instance.HandPiece == currentHandPiece)
        {
            OrionWrapper.Instance.HandPiece = null;
        }
    }
    //Z校正-捕捉四點校正點位
    public void CaptureCalibrationPoint()
    {
        //if (IsFixCalibration)
        //{
        //    if (Sprite_CalibrationPoint != null && IMG_ZCalibration_Hint != null)
        //    {
        //        if (OrionWrapper.Instance != null)
        //        {
        //            OrionWrapper.Instance.CaptureZCaliPoint(OrionWrapper.Instance.errorIndex[currentCalibrationIndex]);
        //        }

        //        currentCalibrationIndex++;
        //        if (currentCalibrationIndex < OrionWrapper.Instance.errorIndex.Length)
        //        {
        //            IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[OrionWrapper.Instance.errorIndex[currentCalibrationIndex]];
        //        }
        //        else
        //        {
        //            if(OrionWrapper.Instance != null)
        //            {
        //                currentCalibrationIndex = 0;
        //                int _pColor = -1;
        //                bool nullBool = false;
        //                OrionWrapper.Instance.DoZCalibration(out _pColor, out nullBool);

        //                Color_Result = Color.white;
        //                switch (_pColor)
        //                {
        //                    case 0:
        //                        Color_Result = Color.green;
        //                        break;
        //                    case 1:
        //                        Color_Result = Color.red;
        //                        break;
        //                    default:
        //                        Color_Result = Color.red;
        //                        break;
        //                }
        //                if (IMG_ZCalibration_Result != null)
        //                {
        //                    IMG_ZCalibration_Result.color = Color_Result;
        //                }

        //                IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[0];
        //            }
        //        }
        //    }
        //}
        //else
        //{
        if (Sprite_CalibrationPoint != null && IMG_ZCalibration_Hint != null)
        {
            if (OrionWrapper.Instance != null)
            {
                OrionWrapper.Instance.CaptureZCaliPoint(currentCalibrationIndex);
            }

            currentCalibrationIndex++;
            if (currentCalibrationIndex < Sprite_CalibrationPoint.Length)
            {
                IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[currentCalibrationIndex];
            }
            else
            {
                if (OrionWrapper.Instance != null)
                {
                    currentCalibrationIndex = 0;
                    int _pColor = -1;
                    OrionWrapper.Instance.DoZCalibration(false, false, out _pColor, out IsFixCalibration);
                    //Debug.LogError($"{_pColor}");

                    Color_Result = Color.white;
                    if(_pColor == 0)
                    {
                        Color_Result = Color.green;
                    }
                    else
                    {
                        Color_Result = Color.red;
                    }

                    if (IMG_ZCalibration_Result != null)
                    {
                        IMG_ZCalibration_Result.color = Color_Result;
                    }

                    if (OrionWrapper.Instance.errorIndex[0] != -1)
                    {
                        IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[OrionWrapper.Instance.errorIndex[0]];
                    }
                    else
                    {
                        IMG_ZCalibration_Hint.sprite = Sprite_CalibrationPoint[0];
                    }
                }
            }
            Debug.Log($"已切換圖片為{IMG_ZCalibration_Hint.sprite}");
        }
        //}
        //return;
    }
}
