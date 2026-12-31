' MACHINE CODE THAT ONLY WORKS AT ITS OWN ADDRESS
' This code has a CALL, a JP and a table that holds an address. It adds up 1, 2, 3 and 4 and doubles the answer.
' Moving it would break the table, so the compiler leaves it where it is. (Try --preserve-rem relocate to see the warnings.)
'
'   23760  CD DA 5C     CALL 23770
'          C3 EE 5C     JP 23790
'   23770  2A F6 5C     LD HL,(table)   ; where the numbers are
'          ...          adds them up in C
'   23790  ...          BC = C * 2, RET
'   table  DEFW nums
'   nums   DEFB 1,2,3,4,0
1 REM {0xCDDA5CC3EE5C000000002AF65C0100007EB7C8814F2318F80000000000007926006929444DC9F85C0102030400}
10 PRINT "Answer: ";USR 23760
20 IF USR 23760=20 THEN PRINT "The code still works"
